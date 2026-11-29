import argparse
import csv
import os
import shutil
import subprocess
import sys
from pathlib import Path


SUCCESS_MARKER = "Build Finished, Result: Success."
BACKUP_NAME = "RussoBaltTheRoad_BackUpThisFolder_ButDontShipItWithYourGame"


def positive_timeout(value):
    timeout = int(value)
    if timeout <= 0:
        raise argparse.ArgumentTypeError("timeout must be greater than zero")
    return timeout


def unity_is_running():
    if os.name != "nt":
        return False
    try:
        result = subprocess.run(
            ["tasklist", "/FI", "IMAGENAME eq Unity.exe", "/FO", "CSV", "/NH"],
            capture_output=True,
            text=True,
            encoding="utf-8",
            errors="replace",
            timeout=10,
        )
    except (OSError, subprocess.TimeoutExpired) as exc:
        raise RuntimeError(f"Unable to verify whether Unity.exe is running; refusing to replace Builds: {exc}") from exc
    if result.returncode != 0:
        raise RuntimeError(
            "Unable to verify whether Unity.exe is running; refusing to replace Builds. "
            f"tasklist exit code: {result.returncode}"
        )
    for row in csv.reader(result.stdout.splitlines()):
        if row and row[0].strip().strip('"').casefold() == "unity.exe":
            return True
    return False


def verify_fullscreen_settings(project):
    settings_file = project / "ProjectSettings" / "ProjectSettings.asset"
    if not settings_file.is_file():
        raise FileNotFoundError(settings_file)
    values = {}
    for line in settings_file.read_text(encoding="utf-8", errors="replace").splitlines():
        if ":" in line:
            key, value = line.split(":", 1)
            values[key.strip()] = value.strip()
    expected = {"fullscreenMode": "1", "defaultIsNativeResolution": "1"}
    incorrect = [f"{key}={values.get(key)!r}" for key, value in expected.items() if values.get(key) != value]
    if incorrect:
        raise RuntimeError(
            "Refusing build: standalone fullscreen/native-resolution settings are incorrect: "
            + ", ".join(incorrect)
        )


def verify_fog_settings(project):
    settings_file = project / "ProjectSettings" / "GraphicsSettings.asset"
    if not settings_file.is_file():
        raise FileNotFoundError(settings_file)
    values = {}
    for line in settings_file.read_text(encoding="utf-8", errors="replace").splitlines():
        if ":" in line:
            key, value = line.split(":", 1)
            values[key.strip()] = value.strip()
    if values.get("m_FogStripping") == "0":
        raise RuntimeError("Refusing build: automatic fog stripping can remove runtime fog variants")
    for key in ("m_FogKeepLinear", "m_FogKeepExp", "m_FogKeepExp2"):
        if values.get(key) != "1":
            raise RuntimeError(f"Refusing build: {key} must retain fog shader variants")


def verify_release(executable, data, unity_player, log, returncode, log_text):
    problems = []
    if returncode != 0:
        problems.append(f"Unity exit code {returncode}")
    if not executable.is_file() or executable.stat().st_size == 0:
        problems.append(f"missing or empty executable: {executable}")
    if not data.is_dir():
        problems.append(f"missing Data folder: {data}")
    else:
        try:
            if not any(data.iterdir()):
                problems.append(f"empty Data folder: {data}")
        except OSError as exc:
            problems.append(f"cannot inspect Data folder: {exc}")
    if not unity_player.is_file() or unity_player.stat().st_size == 0:
        problems.append(f"missing or empty UnityPlayer.dll: {unity_player}")
    if SUCCESS_MARKER not in log_text:
        problems.append(f"success marker absent from {log}")
    if problems:
        raise RuntimeError("Release build failed:\n- " + "\n- ".join(problems))


def remove_if_present(path):
    if path.is_symlink() or path.is_file():
        path.unlink()
    elif path.exists():
        shutil.rmtree(path)


def build_release(args):
    root = Path(__file__).resolve().parents[1]
    project = root / "unity-project"
    builds = root / "Builds"
    unity = args.unity.expanduser().resolve()

    if builds.name.casefold() != "builds" or builds.parent != root:
        raise RuntimeError("Refusing to clean an unexpected build directory")
    if builds.is_symlink():
        raise RuntimeError(f"Refusing to replace a linked Builds directory: {builds}")
    if builds.exists() and not builds.is_dir():
        raise RuntimeError(f"Builds exists but is not a directory: {builds}")
    if not unity.is_file():
        raise FileNotFoundError(unity)
    verify_fullscreen_settings(project)
    verify_fog_settings(project)
    if unity_is_running():
        raise RuntimeError("Close the Unity Editor before cleaning Builds and starting a release build")

    # Replacing Builds is intentional: only this invocation's fresh output may ship.
    if builds.exists():
        shutil.rmtree(builds)
    builds.mkdir(parents=True)

    executable = builds / "RussoBaltTheRoad.exe"
    data = builds / "RussoBaltTheRoad_Data"
    unity_player = builds / "UnityPlayer.dll"
    log = builds / "build.log"
    command = [
        str(unity),
        "-batchmode",
        "-nographics",
        "-projectPath",
        str(project),
        "-buildWindows64Player",
        str(executable),
        "-quit",
        "-logFile",
        str(log),
    ]
    try:
        result = subprocess.run(command, timeout=args.timeout)
    except subprocess.TimeoutExpired as exc:
        raise RuntimeError(f"Unity build timed out after {args.timeout}s; inspect {log}") from exc
    except OSError as exc:
        raise RuntimeError(f"Unable to start Unity release build: {exc}") from exc

    log_text = log.read_text(encoding="utf-8", errors="replace") if log.is_file() else ""
    # Keep the log and all partial output on failure for diagnosis.
    verify_release(executable, data, unity_player, log, result.returncode, log_text)

    cleanup_errors = []
    for path in (log, builds / BACKUP_NAME):
        try:
            remove_if_present(path)
        except OSError as exc:
            cleanup_errors.append(f"{path}: {exc}")
    if cleanup_errors:
        raise RuntimeError("Build succeeded but release cleanup failed:\n- " + "\n- ".join(cleanup_errors))

    print(f"Release build ready: {executable}")
    print("Removed build.log and the Unity backup folder; retained all runtime files.")


def main():
    parser = argparse.ArgumentParser(description="Build and clean a fresh RussoBalt The Road Windows release")
    parser.add_argument("--unity", type=Path, default=Path("C:/Program Files/Unity/Hub/Editor/6000.6.10f1/Editor/Unity.exe"))
    parser.add_argument("--timeout", type=positive_timeout, default=1800)
    args = parser.parse_args()
    try:
        build_release(args)
    except Exception as exc:
        print(f"ERROR: {exc}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
