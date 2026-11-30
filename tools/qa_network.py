#!/usr/bin/env python3
import argparse
import ctypes
import json
import re
import subprocess
import time
from pathlib import Path

from qa_standalone import (
    DWORD,
    HWND,
    QAError,
    VK_W,
    WNDENUMPROC,
    WindowsAPI,
    looks_like_hud,
    looks_like_main_menu,
    save_png,
)


MAIN_NETWORK = (0.215, 0.255)
NETWORK_HOST = (0.260, 0.515)
NETWORK_JOIN = (0.725, 0.515)
LOBBY_TRACK = (0.240, 0.680)
LOBBY_LAPS = (0.545, 0.680)
LOBBY_WEATHER = (0.805, 0.680)
LOBBY_READY = (0.249, 0.135)
LOBBY_START = (0.470, 0.135)
VK_RETURN = 0x0D


class Peer:
    def __init__(self, api, exe, name, run_dir):
        self.api = api
        self.name = name
        self.run_dir = run_dir
        self.log_path = run_dir / f"{name}.log"
        self.process = subprocess.Popen(
            [str(exe), "-skipIntro", "-qaWindowed", "-logFile", str(self.log_path)],
            cwd=str(exe.parent),
            stdin=subprocess.DEVNULL,
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
            close_fds=True,
        )
        self.hwnd = None
        self.report = {"name": name, "pid": self.process.pid, "log": str(self.log_path), "inputs": []}

    def ensure_alive(self):
        code = self.process.poll()
        if code is not None:
            raise QAError(f"{self.name} exited with code {code}", self.name)

    def find_window(self, timeout=60):
        deadline = time.monotonic() + timeout
        while time.monotonic() < deadline:
            self.ensure_alive()
            windows = self.api.windows_for_pid(self.process.pid)
            if windows:
                self.hwnd = windows[0]["hwnd"]
                left = 0 if self.name == "host" else 960
                self.api.user32.SetWindowPos(self.hwnd, 0, left, 80, 0, 0, 0x0001 | 0x0004)
                return
            time.sleep(0.2)
        raise QAError(f"{self.name} window did not appear", self.name)

    def activate(self):
        self.ensure_alive()
        self.api.user32.AllowSetForegroundWindow(self.process.pid)
        self.api.user32.ShowWindow(self.hwnd, 9)
        deadline = time.monotonic() + 10
        while time.monotonic() < deadline:
            if int(self.api.user32.GetForegroundWindow() or 0) == int(self.hwnd):
                return
            self.api.user32.SetForegroundWindow(self.hwnd)
            time.sleep(0.12)
            if int(self.api.user32.GetForegroundWindow() or 0) == int(self.hwnd):
                return
            self.api.user32.keybd_event(0x12, 0, 0, 0)
            self.api.user32.keybd_event(0x09, 0, 0, 0)
            self.api.user32.keybd_event(0x09, 0, 2, 0)
            self.api.user32.keybd_event(0x12, 0, 2, 0)
            time.sleep(0.25)
        raise QAError(f"Could not foreground {self.name}", self.name)

    def details(self):
        self.ensure_alive()
        return self.api.window_details(self.hwnd, self.process.pid)

    def grab(self):
        self.activate()
        return self.api.capture_client(self.hwnd, self.details())

    def capture(self, stage):
        frame = self.grab()
        path = self.run_dir / f"{stage}.png"
        save_png(frame, path, None)
        self.report.setdefault("screenshots", []).append({"stage": stage, "path": str(path)})
        return frame

    def click(self, point, label):
        self.activate()
        details = self.details()
        left, top, right, bottom = details["client_rect"]
        x = round(left + point[0] * (right - left))
        y = round(top + (1.0 - point[1]) * (bottom - top))
        self.api.move_absolute(x, y)
        time.sleep(0.12)
        self.activate()
        self.api.mouse_button(True)
        time.sleep(0.06)
        self.api.mouse_button(False)
        self.report["inputs"].append({"type": "click", "label": label, "point": list(point)})
        time.sleep(0.45)

    def key(self, virtual_key, up=False):
        self.activate()
        self.api.key(virtual_key, up=up)
        self.report["inputs"].append({"type": "key_up" if up else "key_down", "key": virtual_key})

    def wait_main_menu(self, timeout=60):
        deadline = time.monotonic() + timeout
        while time.monotonic() < deadline:
            dismiss_firewall_prompts(self.api, {self.process.pid})
            frame = self.grab()
            if looks_like_main_menu(frame):
                return
            time.sleep(0.2)
        self.capture(f"failure_{self.name}_main_menu")
        raise QAError(f"{self.name} did not reach MainMenu", self.name)

    def wait_hud(self, timeout=50):
        deadline = time.monotonic() + timeout
        next_skip = 0.0
        while time.monotonic() < deadline:
            frame = self.grab()
            if looks_like_hud(frame):
                return
            if time.monotonic() >= next_skip:
                self.key(VK_RETURN)
                self.key(VK_RETURN, up=True)
                next_skip = time.monotonic() + 2.0
            time.sleep(0.2)
        self.capture(f"failure_{self.name}_hud")
        raise QAError(f"{self.name} did not reach race HUD", self.name)

    def close(self):
        if self.process.poll() is None:
            self.process.terminate()
            try:
                self.process.wait(timeout=10)
            except subprocess.TimeoutExpired:
                self.process.kill()
                self.process.wait(timeout=5)


def read_log(path):
    return path.read_text(encoding="utf-8", errors="replace") if path.exists() else ""


def dismiss_firewall_prompts(api, game_pids):
    dialogs = []

    @WNDENUMPROC
    def callback(hwnd, _):
        if not api.user32.IsWindowVisible(hwnd):
            return 1
        pid = DWORD()
        api.user32.GetWindowThreadProcessId(hwnd, ctypes.byref(pid))
        if pid.value in game_pids:
            return 1
        title = api.window_text(hwnd)
        lowered = title.lower()
        if "безопасность" in lowered or "брандмауэр" in lowered or "firewall" in lowered:
            dialogs.append(int(hwnd))
        return 1

    api.user32.EnumWindows(callback, 0)
    for hwnd in dialogs:
        api.user32.SetForegroundWindow(hwnd)
        time.sleep(0.2)
        api.user32.keybd_event(0x0D, 0, 0, 0)
        api.user32.keybd_event(0x0D, 0, 2, 0)
    return bool(dialogs)


def max_speed(log):
    values = [float(value.replace(",", ".")) for value in re.findall(r"speed=([0-9]+(?:[.,][0-9]+)?)", log)]
    return max(values, default=0.0)


def lobby_settings(log):
    matches = re.findall(r"\[Lobby\] Settings track=(\S+) raceType=(\d+) laps=(\d+) weather=(\d+)", log)
    return matches[-1] if matches else None


def race_scene(log):
    matches = re.findall(r"\[Race\] Scene=(\S+) track=(\S+) network=(True|False) laps=(\d+)", log)
    return matches[-1] if matches else None


def validate_logs(host, client):
    host_log = read_log(host.log_path)
    client_log = read_log(client.log_path)
    host_settings = lobby_settings(host_log)
    client_settings = lobby_settings(client_log)
    host_scene = race_scene(host_log)
    client_scene = race_scene(client_log)
    checks = {
        "host_connected_client_1": "[LAN] Игрок подключился: 1" in host_log,
        "client_owner_role": "role=client/owner" in client_log,
        "client_local_throttle": re.search(r"localThrottle=1[.,]00", client_log) is not None,
        "client_server_throttle": re.search(r"serverThrottle=1[.,]00", client_log) is not None,
        "host_proxy_role": "role=server/proxy" in host_log,
        "host_received_throttle": "role=server/proxy" in host_log and re.search(r"serverThrottle=1[.,]00", host_log) is not None,
        "client_moved": max_speed(client_log) > 0.1,
        "host_saw_client_moved": max_speed(host_log) > 0.1,
        "host_settings_logged": host_settings is not None,
        "client_settings_logged": client_settings is not None,
        "settings_match": host_settings is not None and host_settings == client_settings,
        "host_changed_track": host_settings is not None and host_settings[0] != "winter_departure",
        "same_race_scene": host_scene is not None and host_scene == client_scene,
        "network_race_scene": host_scene is not None and host_scene[2] == "True",
        "no_runtime_exceptions": not any(token in host_log + client_log for token in ("NullReferenceException", "System.Exception", "CS0")),
    }
    return checks, {"host": host_log, "client": client_log}


def run(args):
    run_dir = args.output.resolve()
    run_dir.mkdir(parents=True, exist_ok=True)
    api = WindowsAPI()
    host = Peer(api, args.exe, "host", run_dir)
    client = Peer(api, args.exe, "client", run_dir)
    report = {"version": "0.9.1", "executable": str(args.exe.resolve()), "peers": [host.report, client.report], "checks": {}}
    try:
        host.find_window()
        client.find_window()
        host.wait_main_menu()
        client.wait_main_menu()
        host.capture("01_host_main_menu")
        client.capture("02_client_main_menu")

        host.click(MAIN_NETWORK, "Host network menu")
        client.click(MAIN_NETWORK, "Client network menu")
        time.sleep(0.8)
        host.click(NETWORK_HOST, "Create game")
        time.sleep(2.0)
        api.user32.keybd_event(VK_RETURN, 0, 0, 0)
        api.user32.keybd_event(VK_RETURN, 0, 2, 0)
        time.sleep(1.0)
        api.user32.keybd_event(VK_RETURN, 0, 0, 0)
        api.user32.keybd_event(VK_RETURN, 0, 2, 0)
        time.sleep(2.0)
        client.click(NETWORK_JOIN, "Connect to host")
        time.sleep(4.0)
        host.capture("03_host_lobby")
        client.capture("04_client_lobby")

        host.click(LOBBY_TRACK, "Cycle track")
        host.click(LOBBY_LAPS, "Cycle laps")
        host.click(LOBBY_WEATHER, "Cycle weather")
        time.sleep(0.8)
        host.capture("05_host_configured_lobby")
        client.capture("06_client_configured_lobby")

        host.click((0.50, 0.50), "Defocus host name field")
        client.click((0.50, 0.50), "Defocus client name field")
        host.click(LOBBY_READY, "Host ready")
        client.click(LOBBY_READY, "Client ready")
        time.sleep(1.5)
        host.click(LOBBY_START, "Start race")
        host.wait_hud()
        client.wait_hud()
        time.sleep(8.0)
        host.capture("07_host_race_start")
        client.capture("08_client_race_start")

        client.key(VK_W)
        time.sleep(12.0)
        client.key(VK_W, up=True)
        time.sleep(1.0)
        host.capture("09_host_after_client_throttle")
        client.capture("10_client_after_throttle")
        time.sleep(0.5)
    finally:
        host.close()
        client.close()

    checks, logs = validate_logs(host, client)
    report["checks"] = checks
    report["max_speed"] = {"host_observed": max_speed(logs["host"]), "client_observed": max_speed(logs["client"])}
    report["lobby_settings"] = {"host": lobby_settings(logs["host"]), "client": lobby_settings(logs["client"])}
    report["race_scene"] = {"host": race_scene(logs["host"]), "client": race_scene(logs["client"])}
    report["passed"] = all(checks.values())
    (run_dir / "report.json").write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
    if not report["passed"]:
        failed = [name for name, passed in checks.items() if not passed]
        raise QAError("Network QA failed: " + ", ".join(failed), "network")
    return report


def main():
    root = Path(__file__).resolve().parents[1]
    parser = argparse.ArgumentParser(description="Validate two standalone RussoBalt The Road network peers")
    parser.add_argument("--exe", type=Path, default=root / "Builds" / "RussoBaltTheRoad.exe")
    parser.add_argument("--output", type=Path, default=root / "previews" / "QA_v091_Network")
    args = parser.parse_args()
    try:
        report = run(args)
    except Exception as exc:
        print(f"ERROR: {exc}", file=__import__("sys").stderr)
        return 1
    print(json.dumps({"passed": report["passed"], "max_speed": report["max_speed"], "output": str(args.output.resolve())}, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
