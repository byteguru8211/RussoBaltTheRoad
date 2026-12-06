import argparse
import ctypes
import hashlib
import json
import math
import os
import struct
import subprocess
import sys
import tempfile
import time
import uuid
import zlib
from datetime import datetime, timezone
from pathlib import Path


# Unity UI anchors are bottom-left normalized. These are button centers derived
# from MainMenuUI, RaceSelectionUI, PreRaceController, StoryUI and SettingsUI.
MAIN_SETTINGS = (0.515, 0.475)          # Settings: x .39-.64, y .43-.52
SETTINGS_CHASE = (0.30064, 0.43475)     # SettingsPanel Camera_0 (chase)
SETTINGS_SAVE = (0.63000, 0.10400)      # SettingsPanel Save (inside the right-hand button)
MAIN_EXPEDITION = (0.215, 0.475)        # Expedition: x .07-.36, y .43-.52
TRACK_WINTER = (0.1075, 0.714)          # First track card: x .04-.175, y .663-.765
MODE_CIRCUIT = (0.1375, 0.260)          # Circuit: x .04-.235, y .225-.295
SELECTION_START = (0.820, 0.280)        # Start: x .68-.96, y .235-.325
PRE_RACE_START = (0.3075, 0.100)        # Start: x .185-.43, y .055-.145
PRE_RACE_LAPS = (0.610, 0.206)          # Laps: x .50-.72, y .185-.227
PRE_RACE_DIFFICULTY = (0.840, 0.206)    # Difficulty: x .74-.94, y .185-.227
STORY_SKIP = (0.155, 0.100)             # Skip: x .06-.25, y .06-.14
NEUTRAL_POINTER = (0.950, 0.020)

GWL_STYLE = -16
WS_BORDER = 0x00800000
WS_CAPTION = 0x00C00000
WS_DLGFRAME = 0x00400000
WS_THICKFRAME = 0x00040000
WS_MAXIMIZE = 0x01000000
MONITOR_DEFAULTTONEAREST = 2
SM_CXSCREEN = 0
SM_CYSCREEN = 1
SM_XVIRTUALSCREEN = 76
SM_YVIRTUALSCREEN = 77
SM_CXVIRTUALSCREEN = 78
SM_CYVIRTUALSCREEN = 79
SRCCOPY = 0x00CC0020
CAPTUREBLT = 0x40000000
BI_RGB = 0
DIB_RGB_COLORS = 0
INPUT_MOUSE = 0
INPUT_KEYBOARD = 1
MOUSEEVENTF_MOVE = 0x0001
MOUSEEVENTF_LEFTDOWN = 0x0002
MOUSEEVENTF_LEFTUP = 0x0004
MOUSEEVENTF_ABSOLUTE = 0x8000
KEYEVENTF_KEYUP = 0x0002
VK_W = 0x57
VK_N = 0x4E
VK_C = 0x43

HWND = ctypes.c_void_p
HDC = ctypes.c_void_p
HGDIOBJ = ctypes.c_void_p
HBITMAP = ctypes.c_void_p
DWORD = ctypes.c_ulong
LONG = ctypes.c_long
UINT = ctypes.c_uint
ULONG_PTR = ctypes.c_size_t
LPARAM = ctypes.c_ssize_t
WNDENUMPROC = ctypes.WINFUNCTYPE(ctypes.c_int, HWND, LPARAM)


class RECT(ctypes.Structure):
    _fields_ = [("left", LONG), ("top", LONG), ("right", LONG), ("bottom", LONG)]


class POINT(ctypes.Structure):
    _fields_ = [("x", LONG), ("y", LONG)]


class MONITORINFOEXW(ctypes.Structure):
    _fields_ = [
        ("cbSize", DWORD),
        ("rcMonitor", RECT),
        ("rcWork", RECT),
        ("dwFlags", DWORD),
        ("szDevice", ctypes.c_wchar * 32),
    ]


class BITMAPINFOHEADER(ctypes.Structure):
    _fields_ = [
        ("biSize", DWORD),
        ("biWidth", LONG),
        ("biHeight", LONG),
        ("biPlanes", ctypes.c_ushort),
        ("biBitCount", ctypes.c_ushort),
        ("biCompression", DWORD),
        ("biSizeImage", DWORD),
        ("biXPelsPerMeter", LONG),
        ("biYPelsPerMeter", LONG),
        ("biClrUsed", DWORD),
        ("biClrImportant", DWORD),
    ]


class MOUSEINPUT(ctypes.Structure):
    _fields_ = [
        ("dx", LONG),
        ("dy", LONG),
        ("mouseData", DWORD),
        ("dwFlags", DWORD),
        ("time", DWORD),
        ("dwExtraInfo", ULONG_PTR),
    ]


class KEYBDINPUT(ctypes.Structure):
    _fields_ = [
        ("wVk", ctypes.c_ushort),
        ("wScan", ctypes.c_ushort),
        ("dwFlags", DWORD),
        ("time", DWORD),
        ("dwExtraInfo", ULONG_PTR),
    ]


class HARDWAREINPUT(ctypes.Structure):
    _fields_ = [("uMsg", DWORD), ("wParamL", ctypes.c_ushort), ("wParamH", ctypes.c_ushort)]


class INPUTUNION(ctypes.Union):
    _fields_ = [("mouse", MOUSEINPUT), ("keyboard", KEYBDINPUT), ("hardware", HARDWAREINPUT)]


class INPUT(ctypes.Structure):
    _fields_ = [("type", DWORD), ("union", INPUTUNION)]


class QAError(RuntimeError):
    def __init__(self, message, stage="standalone"):
        super().__init__(message)
        self.stage = stage


def utc_now():
    return datetime.now(timezone.utc).isoformat()


def add_error(report, stage, error):
    message = str(error)
    if not any(item["stage"] == stage and item["message"] == message for item in report["errors"]):
        report["errors"].append({"stage": stage, "message": message, "at_utc": utc_now()})


def add_warning(report, message):
    if message not in report["warnings"]:
        report["warnings"].append(message)


def rect_values(rect):
    return [rect.left, rect.top, rect.right, rect.bottom]


def rect_size(rect):
    return [rect.right - rect.left, rect.bottom - rect.top]


class WindowsAPI:
    def __init__(self):
        self.user32 = ctypes.WinDLL("user32", use_last_error=True)
        self.gdi32 = ctypes.WinDLL("gdi32", use_last_error=True)
        self.kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
        self._bind()
        self.dpi_aware = self._enable_dpi_awareness()

    def _bind(self):
        u = self.user32
        u.EnumWindows.argtypes = [WNDENUMPROC, LPARAM]
        u.EnumWindows.restype = ctypes.c_int
        u.GetWindowThreadProcessId.argtypes = [HWND, ctypes.POINTER(DWORD)]
        u.GetWindowThreadProcessId.restype = DWORD
        u.AttachThreadInput.argtypes = [DWORD, DWORD, ctypes.c_int]
        u.AttachThreadInput.restype = ctypes.c_int
        u.IsWindowVisible.argtypes = [HWND]
        u.IsWindowVisible.restype = ctypes.c_int
        u.GetWindowTextW.argtypes = [HWND, ctypes.c_wchar_p, ctypes.c_int]
        u.GetWindowTextW.restype = ctypes.c_int
        u.GetClassNameW.argtypes = [HWND, ctypes.c_wchar_p, ctypes.c_int]
        u.GetClassNameW.restype = ctypes.c_int
        u.GetWindowRect.argtypes = [HWND, ctypes.POINTER(RECT)]
        u.GetWindowRect.restype = ctypes.c_int
        u.GetClientRect.argtypes = [HWND, ctypes.POINTER(RECT)]
        u.GetClientRect.restype = ctypes.c_int
        u.ClientToScreen.argtypes = [HWND, ctypes.POINTER(POINT)]
        u.ClientToScreen.restype = ctypes.c_int
        u.GetForegroundWindow.argtypes = []
        u.GetForegroundWindow.restype = HWND
        u.SetForegroundWindow.argtypes = [HWND]
        u.SetForegroundWindow.restype = ctypes.c_int
        u.AllowSetForegroundWindow.argtypes = [DWORD]
        u.AllowSetForegroundWindow.restype = ctypes.c_int
        u.ShowWindow.argtypes = [HWND, ctypes.c_int]
        u.ShowWindow.restype = ctypes.c_int
        u.SetWindowPos.argtypes = [HWND, HWND, ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_int, UINT]
        u.SetWindowPos.restype = ctypes.c_int
        u.BringWindowToTop.argtypes = [HWND]
        u.BringWindowToTop.restype = ctypes.c_int
        u.SwitchToThisWindow.argtypes = [HWND, ctypes.c_int]
        u.SwitchToThisWindow.restype = None
        u.MonitorFromWindow.argtypes = [HWND, DWORD]
        u.MonitorFromWindow.restype = HWND
        u.GetMonitorInfoW.argtypes = [HWND, ctypes.POINTER(MONITORINFOEXW)]
        u.GetMonitorInfoW.restype = ctypes.c_int
        u.GetWindowLongPtrW.argtypes = [HWND, ctypes.c_int]
        u.GetWindowLongPtrW.restype = ULONG_PTR
        u.IsIconic.argtypes = [HWND]
        u.IsIconic.restype = ctypes.c_int
        u.IsZoomed.argtypes = [HWND]
        u.IsZoomed.restype = ctypes.c_int
        u.GetSystemMetrics.argtypes = [ctypes.c_int]
        u.GetSystemMetrics.restype = ctypes.c_int
        u.GetDC.argtypes = [HWND]
        u.GetDC.restype = HDC
        u.ReleaseDC.argtypes = [HWND, HDC]
        u.ReleaseDC.restype = ctypes.c_int
        u.SendInput.argtypes = [UINT, ctypes.POINTER(INPUT), ctypes.c_int]
        u.SendInput.restype = UINT
        u.MapVirtualKeyW.argtypes = [UINT, UINT]
        u.MapVirtualKeyW.restype = UINT
        u.PostMessageW.argtypes = [HWND, UINT, ctypes.c_size_t, LPARAM]
        u.PostMessageW.restype = ctypes.c_int
        u.keybd_event.argtypes = [ctypes.c_ubyte, ctypes.c_ubyte, ctypes.c_ulong, ctypes.c_size_t]
        u.keybd_event.restype = None
        if hasattr(u, "GetDpiForWindow"):
            u.GetDpiForWindow.argtypes = [HWND]
            u.GetDpiForWindow.restype = UINT
        if hasattr(u, "SetProcessDpiAwarenessContext"):
            u.SetProcessDpiAwarenessContext.argtypes = [ctypes.c_void_p]
            u.SetProcessDpiAwarenessContext.restype = ctypes.c_int
        u.SetProcessDPIAware.argtypes = []
        u.SetProcessDPIAware.restype = ctypes.c_int

        g = self.gdi32
        g.CreateCompatibleDC.argtypes = [HDC]
        g.CreateCompatibleDC.restype = HDC
        g.CreateCompatibleBitmap.argtypes = [HDC, ctypes.c_int, ctypes.c_int]
        g.CreateCompatibleBitmap.restype = HBITMAP
        g.SelectObject.argtypes = [HDC, HGDIOBJ]
        g.SelectObject.restype = HGDIOBJ
        g.BitBlt.argtypes = [HDC, ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_int, HDC, ctypes.c_int, ctypes.c_int, DWORD]
        g.BitBlt.restype = ctypes.c_int
        g.GetDIBits.argtypes = [HDC, HBITMAP, UINT, UINT, ctypes.c_void_p, ctypes.POINTER(BITMAPINFOHEADER), UINT]
        g.GetDIBits.restype = ctypes.c_int
        g.DeleteObject.argtypes = [HGDIOBJ]
        g.DeleteObject.restype = ctypes.c_int
        g.DeleteDC.argtypes = [HDC]
        g.DeleteDC.restype = ctypes.c_int

        k = self.kernel32
        k.GetCurrentThreadId.argtypes = []
        k.GetCurrentThreadId.restype = DWORD

    def _enable_dpi_awareness(self):
        if hasattr(self.user32, "SetProcessDpiAwarenessContext"):
            if self.user32.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4)):
                return True
        return bool(self.user32.SetProcessDPIAware())

    def window_text(self, hwnd, class_name=False):
        buffer = ctypes.create_unicode_buffer(512)
        function = self.user32.GetClassNameW if class_name else self.user32.GetWindowTextW
        function(hwnd, buffer, len(buffer))
        return buffer.value

    def windows_for_pid(self, pid):
        windows = []

        @WNDENUMPROC
        def callback(hwnd, _):
            process_id = DWORD()
            self.user32.GetWindowThreadProcessId(hwnd, ctypes.byref(process_id))
            if process_id.value != pid or not self.user32.IsWindowVisible(hwnd):
                return 1
            title = self.window_text(hwnd)
            if not title:
                return 1
            rect = RECT()
            if not self.user32.GetWindowRect(hwnd, ctypes.byref(rect)):
                return 1
            width = rect.right - rect.left
            height = rect.bottom - rect.top
            if width <= 0 or height <= 0:
                return 1
            windows.append({
                "hwnd": int(hwnd),
                "title": title,
                "class_name": self.window_text(hwnd, class_name=True),
                "rect": rect_values(rect),
                "area": width * height,
            })
            return 1

        if not self.user32.EnumWindows(callback, 0):
            raise ctypes.WinError(ctypes.get_last_error())
        return sorted(windows, key=lambda item: item["area"], reverse=True)

    def window_details(self, hwnd, pid):
        window_rect = RECT()
        client_rect = RECT()
        if not self.user32.GetWindowRect(hwnd, ctypes.byref(window_rect)):
            raise ctypes.WinError(ctypes.get_last_error())
        if not self.user32.GetClientRect(hwnd, ctypes.byref(client_rect)):
            raise ctypes.WinError(ctypes.get_last_error())
        origin = POINT(0, 0)
        if not self.user32.ClientToScreen(hwnd, ctypes.byref(origin)):
            raise ctypes.WinError(ctypes.get_last_error())
        client = [origin.x, origin.y, origin.x + client_rect.right, origin.y + client_rect.bottom]

        monitor = self.user32.MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST)
        monitor_info = MONITORINFOEXW()
        monitor_info.cbSize = ctypes.sizeof(monitor_info)
        if not monitor or not self.user32.GetMonitorInfoW(monitor, ctypes.byref(monitor_info)):
            raise ctypes.WinError(ctypes.get_last_error())
        monitor_rect = rect_values(monitor_info.rcMonitor)
        style = int(self.user32.GetWindowLongPtrW(hwnd, GWL_STYLE))
        foreground = int(self.user32.GetForegroundWindow() or 0) == int(hwnd)
        tolerance = 2
        client_sized = (
            abs((client[2] - client[0]) - (monitor_rect[2] - monitor_rect[0])) <= tolerance
            and abs((client[3] - client[1]) - (monitor_rect[3] - monitor_rect[1])) <= tolerance
        )
        window_sized = (
            abs((window_rect.right - window_rect.left) - (monitor_rect[2] - monitor_rect[0])) <= tolerance
            and abs((window_rect.bottom - window_rect.top) - (monitor_rect[3] - monitor_rect[1])) <= tolerance
        )
        covers_monitor = (
            client[0] <= monitor_rect[0] + tolerance
            and client[1] <= monitor_rect[1] + tolerance
            and client[2] >= monitor_rect[2] - tolerance
            and client[3] >= monitor_rect[3] - tolerance
        )
        border_flags = WS_BORDER | WS_CAPTION | WS_DLGFRAME | WS_THICKFRAME
        dpi = int(self.user32.GetDpiForWindow(hwnd)) if hasattr(self.user32, "GetDpiForWindow") else None
        return {
            "hwnd": int(hwnd),
            "pid": pid,
            "title": self.window_text(hwnd),
            "class_name": self.window_text(hwnd, class_name=True),
            "window_rect": rect_values(window_rect),
            "client_rect": client,
            "client_size": [client[2] - client[0], client[3] - client[1]],
            "monitor_rect": monitor_rect,
            "monitor_size": [monitor_rect[2] - monitor_rect[0], monitor_rect[3] - monitor_rect[1]],
            "monitor_device": monitor_info.szDevice,
            "primary_screen_size": [self.user32.GetSystemMetrics(SM_CXSCREEN), self.user32.GetSystemMetrics(SM_CYSCREEN)],
            "dpi": dpi,
            "style": style,
            "borderless": not bool(style & border_flags),
            "maximized": bool(self.user32.IsZoomed(hwnd)),
            "minimized": bool(self.user32.IsIconic(hwnd)),
            "foreground": foreground,
            "native_sized": client_sized and window_sized and covers_monitor and not bool(self.user32.IsIconic(hwnd)),
        }

    def capture_client(self, hwnd, details):
        left, top, right, bottom = details["client_rect"]
        width = right - left
        height = bottom - top
        if width <= 0 or height <= 0:
            raise QAError("Standalone client area is empty", "capture")
        screen_dc = self.user32.GetDC(None)
        if not screen_dc:
            raise ctypes.WinError(ctypes.get_last_error())
        memory_dc = None
        bitmap = None
        old_bitmap = None
        try:
            memory_dc = self.gdi32.CreateCompatibleDC(screen_dc)
            if not memory_dc:
                raise ctypes.WinError(ctypes.get_last_error())
            bitmap = self.gdi32.CreateCompatibleBitmap(screen_dc, width, height)
            if not bitmap:
                raise ctypes.WinError(ctypes.get_last_error())
            old_bitmap = self.gdi32.SelectObject(memory_dc, bitmap)
            if not old_bitmap:
                raise ctypes.WinError(ctypes.get_last_error())
            if not self.gdi32.BitBlt(memory_dc, 0, 0, width, height, screen_dc, left, top, SRCCOPY | CAPTUREBLT):
                raise ctypes.WinError(ctypes.get_last_error())
            info = BITMAPINFOHEADER()
            info.biSize = ctypes.sizeof(BITMAPINFOHEADER)
            info.biWidth = width
            info.biHeight = -height
            info.biPlanes = 1
            info.biBitCount = 32
            info.biCompression = BI_RGB
            stride = width * 4
            buffer = ctypes.create_string_buffer(stride * height)
            rows = self.gdi32.GetDIBits(memory_dc, bitmap, 0, height, ctypes.byref(buffer), ctypes.byref(info), DIB_RGB_COLORS)
            if rows != height:
                raise ctypes.WinError(ctypes.get_last_error())
            return Frame(width, height, buffer.raw[:stride * height], stride)
        finally:
            if memory_dc and old_bitmap:
                self.gdi32.SelectObject(memory_dc, old_bitmap)
            if bitmap:
                self.gdi32.DeleteObject(bitmap)
            if memory_dc:
                self.gdi32.DeleteDC(memory_dc)
            self.user32.ReleaseDC(None, screen_dc)

    def _send(self, item):
        array = (INPUT * 1)()
        array[0] = item
        pointer = ctypes.cast(array, ctypes.POINTER(INPUT))
        sent = self.user32.SendInput(1, pointer, ctypes.sizeof(INPUT))
        if sent != 1:
            raise ctypes.WinError(ctypes.get_last_error())

    def move_absolute(self, x, y):
        virtual_left = self.user32.GetSystemMetrics(SM_XVIRTUALSCREEN)
        virtual_top = self.user32.GetSystemMetrics(SM_YVIRTUALSCREEN)
        virtual_width = self.user32.GetSystemMetrics(SM_CXVIRTUALSCREEN)
        virtual_height = self.user32.GetSystemMetrics(SM_CYVIRTUALSCREEN)
        dx = round((x - virtual_left) * 65535 / max(1, virtual_width - 1))
        dy = round((y - virtual_top) * 65535 / max(1, virtual_height - 1))
        item = INPUT()
        item.type = INPUT_MOUSE
        item.union.mouse = MOUSEINPUT(dx, dy, 0, MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE, 0, 0)
        self._send(item)

    def mouse_button(self, down):
        item = INPUT()
        item.type = INPUT_MOUSE
        item.union.mouse = MOUSEINPUT(0, 0, 0, MOUSEEVENTF_LEFTDOWN if down else MOUSEEVENTF_LEFTUP, 0, 0)
        self._send(item)

    def key(self, virtual_key, up=False):
        scan = self.user32.MapVirtualKeyW(virtual_key, 0)
        item = INPUT()
        item.type = INPUT_KEYBOARD
        item.union.keyboard = KEYBDINPUT(virtual_key, scan, KEYEVENTF_KEYUP if up else 0, 0, 0)
        self._send(item)


class Frame:
    def __init__(self, width, height, data, stride):
        self.width = width
        self.height = height
        self.data = data
        self.stride = stride

    def pixel_rect(self, rect):
        x0, y0, x1, y1 = rect
        left = max(0, min(self.width - 1, int(x0 * self.width)))
        right = max(left + 1, min(self.width, int(x1 * self.width)))
        top = max(0, min(self.height - 1, int((1.0 - y1) * self.height)))
        bottom = max(top + 1, min(self.height, int((1.0 - y0) * self.height)))
        return left, top, right, bottom

    @staticmethod
    def _step(width, height, maximum_samples):
        return max(1, int(math.sqrt(max(1, width * height / maximum_samples))))

    def mean_color(self, rect):
        left, top, right, bottom = self.pixel_rect(rect)
        step = self._step(right - left, bottom - top, 4096)
        red = green = blue = count = 0
        for y in range(top, bottom, step):
            row = y * self.stride
            for x in range(left, right, step):
                index = row + x * 4
                blue += self.data[index]
                green += self.data[index + 1]
                red += self.data[index + 2]
                count += 1
        return [red / count, green / count, blue / count]

    def color_fraction(self, rect, predicate, maximum_samples=20000):
        left, top, right, bottom = self.pixel_rect(rect)
        step = self._step(right - left, bottom - top, maximum_samples)
        matches = count = 0
        for y in range(top, bottom, step):
            row = y * self.stride
            for x in range(left, right, step):
                index = row + x * 4
                if predicate((self.data[index + 2], self.data[index + 1], self.data[index])):
                    matches += 1
                count += 1
        return matches / max(1, count)

    def luma_stats(self, rect=(0, 0, 1, 1)):
        mean = self.mean_color(rect)
        left, top, right, bottom = self.pixel_rect(rect)
        step = self._step(right - left, bottom - top, 4096)
        values = []
        for y in range(top, bottom, step):
            row = y * self.stride
            for x in range(left, right, step):
                index = row + x * 4
                values.append(0.2126 * self.data[index + 2] + 0.7152 * self.data[index + 1] + 0.0722 * self.data[index])
        average = sum(values) / len(values)
        variance = sum((value - average) ** 2 for value in values) / len(values)
        return average, math.sqrt(variance)

    def mean_abs_diff(self, other, rect, maximum_samples=20000):
        if (self.width, self.height) != (other.width, other.height):
            raise QAError("Cannot compare screenshots with different dimensions", "analysis")
        left, top, right, bottom = self.pixel_rect(rect)
        step = self._step(right - left, bottom - top, maximum_samples)
        total = count = 0
        for y in range(top, bottom, step):
            row = y * self.stride
            for x in range(left, right, step):
                index = row + x * 4
                total += abs(self.data[index] - other.data[index])
                total += abs(self.data[index + 1] - other.data[index + 1])
                total += abs(self.data[index + 2] - other.data[index + 2])
                count += 3
        return total / max(1, count)


def png_chunk(kind, data):
    return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xFFFFFFFF)


def write_png_stdlib(frame, path):
    compressor = zlib.compressobj(6)
    compressed = []
    for y in range(frame.height):
        row = frame.data[y * frame.stride:y * frame.stride + frame.width * 4]
        rgb = bytearray(frame.width * 3)
        rgb[0::3] = row[2::4]
        rgb[1::3] = row[1::4]
        rgb[2::3] = row[0::4]
        compressed.append(compressor.compress(b"\x00" + rgb))
    compressed.append(compressor.flush())
    header = struct.pack(">IIBBBBB", frame.width, frame.height, 8, 2, 0, 0, 0)
    with open(path, "wb") as stream:
        stream.write(b"\x89PNG\r\n\x1a\n")
        stream.write(png_chunk(b"IHDR", header))
        stream.write(png_chunk(b"IDAT", b"".join(compressed)))
        stream.write(png_chunk(b"IEND", b""))


def save_png(frame, path, image_module):
    if image_module is not None:
        image = image_module.frombytes("RGB", (frame.width, frame.height), frame.data, "raw", "BGRX", frame.stride, 1)
        image.save(path, format="PNG")
    else:
        write_png_stdlib(frame, path)
    with open(path, "rb") as stream:
        if stream.read(8) != b"\x89PNG\r\n\x1a\n":
            raise QAError(f"Invalid PNG written: {path}", "capture")


def is_dark_green(rgb):
    # The HUD bars are translucent, so over a bright sky they shift towards blue; what
    # matters is that the strip is a dark panel rather than open scenery.
    red, green, blue = rgb
    return max(rgb) < 150 and (red + green + blue) / 3 < 95


def is_brass(rgb):
    red, green, blue = rgb
    return red > 120 and green > 85 and blue < 175 and red > green + 15 and green > blue + 25


def is_bright(rgb):
    return min(rgb) > 160


def is_cream(rgb):
    red, green, blue = rgb
    return red > 210 and green > 200 and blue > 180 and red >= green - 5 and green >= blue - 35


def looks_like_main_menu(frame):
    return (
        is_dark_green(frame.mean_color((0.085, 0.445, 0.130, 0.475)))
        and is_dark_green(frame.mean_color((0.085, 0.335, 0.130, 0.365)))
        and frame.color_fraction((0.07, 0.66, 0.60, 0.83), is_bright) > 0.004
    )


def looks_like_settings(frame):
    chase_color = frame.mean_color((0.260, 0.415, 0.300, 0.450))
    return (
        is_dark_green(frame.mean_color((0.23, 0.06, 0.77, 0.94)))
        and (is_dark_green(chase_color) or is_brass(chase_color))
        and frame.color_fraction((0.32, 0.84, 0.68, 0.91), is_bright) > 0.003
    )


def looks_like_race_selection(frame):
    start_color = frame.mean_color((0.69, 0.245, 0.76, 0.270))
    return (
        (is_dark_green(start_color) or is_brass(start_color))
        and frame.color_fraction((0.04, 0.835, 0.60, 0.890), is_bright) > 0.003
    )


def looks_like_pre_race(frame):
    return (
        is_dark_green(frame.mean_color((0.20, 0.070, 0.40, 0.130)))
        and is_dark_green(frame.mean_color((0.51, 0.190, 0.70, 0.220)))
        and frame.color_fraction((0.04, 0.820, 0.65, 0.880), is_bright) > 0.003
    )


def looks_like_story(frame):
    return (
        is_dark_green(frame.mean_color((0.01, 0.20, 0.58, 0.80)))
        and is_dark_green(frame.mean_color((0.07, 0.075, 0.24, 0.130)))
        and frame.color_fraction((0.06, 0.70, 0.54, 0.82), is_bright) > 0.003
    )


def looks_like_hud(frame):
    pause_color = frame.mean_color((0.950, 0.940, 0.985, 0.980))
    # The dashboard itself is transparent by design, so the HUD is identified by the dark
    # top bar and standings card plus the pause button.
    standings = frame.mean_color((0.02, 0.45, 0.18, 0.84))
    dark_standings = max(standings) < 170 and sum(standings) < 430
    return (
        is_dark_green(frame.mean_color((0.01, 0.960, 0.99, 0.990)))
        and dark_standings
        and (is_dark_green(pause_color) or is_brass(pause_color))
    )


def looks_like_countdown(frame):
    # The countdown is large cream text in the exact screen center. A tight crop
    # and cream-color check avoid mistaking bright scenery/story art for digits.
    return looks_like_hud(frame) and frame.color_fraction((0.38, 0.40, 0.62, 0.60), is_cream) > 0.002


class StandaloneQA:
    def __init__(self, api, exe, run_dir, report, image_module, timeout):
        self.api = api
        self.exe = exe
        self.run_dir = run_dir
        self.report = report
        self.image_module = image_module
        self.started = time.monotonic()
        self.deadline = self.started + timeout
        self.process = None
        self.hwnd = None
        self.fullscreen_verified = False

    def elapsed(self):
        return time.monotonic() - self.started

    def remaining(self):
        value = self.deadline - time.monotonic()
        if value <= 0:
            raise QAError(f"Overall timeout of {self.report['command']['timeout']:g}s expired", "timeout")
        return value

    def sleep(self, duration):
        end = min(self.deadline, time.monotonic() + duration)
        while time.monotonic() < end:
            self.ensure_alive()
            time.sleep(min(0.1, end - time.monotonic()))
        self.remaining()

    def ensure_alive(self):
        if self.process is None:
            raise QAError("Standalone process has not been launched", "process")
        code = self.process.poll()
        if code is not None:
            raise QAError(f"Standalone exited before QA completed (exit code {code})", "process")

    def launch(self):
        self.process = subprocess.Popen(
            [str(self.exe), "-skipIntro"],
            cwd=str(self.exe.parent),
            stdin=subprocess.DEVNULL,
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
            close_fds=True,
        )
        self.report["process"].update({"pid": self.process.pid, "launched": True, "command": [str(self.exe), "-skipIntro"]})
        self.mark("launched")

    def find_window(self):
        end = min(self.deadline, time.monotonic() + 60)
        while time.monotonic() < end:
            self.ensure_alive()
            windows = self.api.windows_for_pid(self.process.pid)
            if windows:
                self.hwnd = windows[0]["hwnd"]
                self.mark("window_ready")
                return
            time.sleep(0.2)
        raise QAError("No visible top-level window appeared for the launched standalone process", "window")

    def activate(self):
        end = min(self.deadline, time.monotonic() + 5)
        self.api.user32.AllowSetForegroundWindow(self.process.pid)
        while time.monotonic() < end:
            self.ensure_alive()
            self.api.user32.SetForegroundWindow(self.hwnd)
            if int(self.api.user32.GetForegroundWindow() or 0) == int(self.hwnd):
                return
            time.sleep(0.1)
        raise QAError("SetForegroundWindow could not make the standalone window foreground", "foreground")

    def details(self):
        self.activate()
        details = self.api.window_details(self.hwnd, self.process.pid)
        details["fullscreen"] = bool(details["foreground"] and details["native_sized"])
        self.report["window"] = details
        self.report["fullscreen"] = {
            "verified": bool(self.fullscreen_verified and details["fullscreen"]),
            "foreground": details["foreground"],
            "native_sized": details["native_sized"],
            "borderless": details["borderless"],
            "client_size": details["client_size"],
            "monitor_size": details["monitor_size"],
        }
        return details

    def verify_fullscreen(self, stage):
        end = min(self.deadline, time.monotonic() + 15)
        last = None
        while time.monotonic() < end:
            last = self.details()
            if last["fullscreen"]:
                self.fullscreen_verified = True
                self.report["fullscreen"]["verified"] = True
                self.report["checks"].append({
                    "name": f"fullscreen_native_{stage}",
                    "passed": True,
                    "client_size": last["client_size"],
                    "monitor_size": last["monitor_size"],
                    "borderless": last["borderless"],
                })
                self.mark(stage)
                return last
            time.sleep(0.2)
        size = last["client_size"] if last else None
        monitor = last["monitor_size"] if last else None
        raise QAError(f"Standalone is not foreground/fullscreen at native monitor size (client={size}, monitor={monitor})", stage)

    def grab(self):
        self.ensure_alive()
        details = self.details()
        if self.fullscreen_verified and not details["fullscreen"]:
            raise QAError("Standalone stopped being foreground/fullscreen/native-sized during QA", "fullscreen")
        return self.api.capture_client(self.hwnd, details)

    def save_frame(self, frame, stage):
        path = self.run_dir / f"{stage}.png"
        save_png(frame, path, self.image_module)
        digest = hashlib.sha256()
        with open(path, "rb") as stream:
            for block in iter(lambda: stream.read(1024 * 1024), b""):
                digest.update(block)
        self.report["screenshots"].append({
            "stage": stage,
            "path": str(path.resolve()),
            "width": frame.width,
            "height": frame.height,
            "bytes": path.stat().st_size,
            "sha256": digest.hexdigest(),
            "at_seconds": round(self.elapsed(), 3),
        })
        return frame

    def capture(self, stage):
        return self.save_frame(self.grab(), stage)

    def wait_for(self, stage, predicate, timeout, stable_frames=2, hint=""):
        end = min(self.deadline, time.monotonic() + timeout)
        matches = 0
        last = None
        while time.monotonic() < end:
            self.ensure_alive()
            last = self.grab()
            if predicate(last):
                matches += 1
                if matches >= stable_frames:
                    self.mark(stage)
                    return last
            else:
                matches = 0
            time.sleep(0.2)
        if last is not None:
            try:
                self.save_frame(last, f"failure_{stage}")
            except Exception as exc:
                add_warning(self.report, f"Could not save failure screenshot: {exc}")
        suffix = f" {hint}" if hint else ""
        raise QAError(f"Timed out waiting for {stage} using layout/pixel evidence.{suffix}", stage)

    def mark(self, stage):
        self.report["timings"][stage] = round(self.elapsed(), 3)
        if stage not in self.report["completed_stages"]:
            self.report["completed_stages"].append(stage)

    def normalized_point(self, point):
        details = self.details()
        left, top, right, bottom = details["client_rect"]
        x = left + point[0] * (right - left)
        y = top + (1.0 - point[1]) * (bottom - top)
        return round(x), round(y)

    def move(self, point):
        self.activate()
        x, y = self.normalized_point(point)
        self.api.move_absolute(x, y)
        self.report["inputs"].append({"type": "mouse_move", "normalized": list(point), "screen": [x, y], "at_seconds": round(self.elapsed(), 3)})

    def click(self, point, label):
        self.move(point)
        self.sleep(0.12)
        self.activate()
        self.api.mouse_button(True)
        self.sleep(0.06)
        self.activate()
        self.api.mouse_button(False)
        self.report["inputs"].append({"type": "mouse_click", "label": label, "normalized": list(point), "at_seconds": round(self.elapsed(), 3)})
        self.sleep(0.45)

    def key_down(self, name, virtual_key):
        self.activate()
        self.api.key(virtual_key)
        self.report["inputs"].append({"type": "key_down", "key": name, "at_seconds": round(self.elapsed(), 3)})

    def key_up(self, name, virtual_key):
        self.activate()
        self.api.key(virtual_key, up=True)
        self.report["inputs"].append({"type": "key_up", "key": name, "at_seconds": round(self.elapsed(), 3)})

    def tap(self, name, virtual_key):
        self.key_down(name, virtual_key)
        self.sleep(0.08)
        self.key_up(name, virtual_key)
        self.sleep(0.25)

    def set_chase_camera(self):
        self.click(MAIN_SETTINGS, "MainMenu Settings")
        self.wait_for("settings_open", looks_like_settings, 10)
        self.capture("02_settings_camera")
        self.click(SETTINGS_CHASE, "Settings chase camera")
        if not is_brass(self.grab().mean_color((0.260, 0.415, 0.300, 0.450))):
            raise QAError("Chase camera button did not become selected", "settings_camera")
        self.click(SETTINGS_SAVE, "Settings save")
        # The menu predicate only passes once the modal panel has been destroyed, so a
        # separate colour probe of the menu backdrop would just re-test the artwork.
        self.wait_for("main_menu_restored", looks_like_main_menu, 10)
        self.report["checks"].append({"name": "camera_reset_to_chase", "passed": True})

    def adjust_controls(self):
        self.move(NEUTRAL_POINTER)
        before_laps = self.capture("06_pre_race_controls_before")
        self.click(PRE_RACE_LAPS, "PreRace laps")
        self.move(NEUTRAL_POINTER)
        after_laps = self.capture("07_pre_race_laps_adjusted")
        laps_difference = before_laps.mean_abs_diff(after_laps, (0.50, 0.180, 0.72, 0.230))
        if laps_difference < 0.01:
            raise QAError("Laps control click produced no visible label change", "laps")
        self.report["adjustments"]["laps"] = {"clicked": True, "visual_difference": round(laps_difference, 4)}

        before_difficulty = self.grab()
        self.click(PRE_RACE_DIFFICULTY, "PreRace difficulty")
        self.move(NEUTRAL_POINTER)
        after_difficulty = self.capture("08_pre_race_adjusted")
        difficulty_difference = before_difficulty.mean_abs_diff(after_difficulty, (0.74, 0.180, 0.94, 0.230))
        if difficulty_difference < 0.01:
            raise QAError("Difficulty control click produced no visible label change", "difficulty")
        self.report["adjustments"]["difficulty"] = {"clicked": True, "visual_difference": round(difficulty_difference, 4)}

    def wait_for_racing(self, story_skip_time):
        end = min(self.deadline, time.monotonic() + 12)
        while time.monotonic() < end:
            frame = self.grab()
            if time.monotonic() - story_skip_time >= 4.3 and looks_like_hud(frame):
                self.mark("racing")
                return frame
            time.sleep(0.15)
        raise QAError("Race HUD did not persist after the story skip and countdown", "racing")

    def drive_and_boost(self):
        before = self.grab()
        pressed = []
        try:
            self.key_down("W", VK_W)
            pressed.append(("W", VK_W))
            self.key_down("N", VK_N)
            pressed.append(("N", VK_N))
            self.sleep(1.2)
            during = self.capture("12_racing_boost")
        finally:
            for name, virtual_key in reversed(pressed):
                try:
                    self.key_up(name, virtual_key)
                except Exception as exc:
                    add_error(self.report, "input_cleanup", exc)
        gauge_difference = before.mean_abs_diff(during, (0.67, 0.055, 0.985, 0.420))
        scenery_difference = before.mean_abs_diff(during, (0.20, 0.250, 0.750, 0.700))
        boost_color = during.mean_color((0.720, 0.4360, 0.950, 0.4405))
        brass_distance = sum((boost_color[i] - (197, 161, 90)[i]) ** 2 for i in range(3)) ** 0.5
        success_distance = sum((boost_color[i] - (111, 139, 118)[i]) ** 2 for i in range(3)) ** 0.5
        boost_visual = success_distance + 12 < brass_distance
        self.report["driving"] = {
            "throttle_key": "W",
            "boost_key": "N",
            "gauge_visual_difference": round(gauge_difference, 4),
            "scenery_visual_difference": round(scenery_difference, 4),
            "boost_visual_evidence": boost_visual,
            "boost_bar_mean_rgb": [round(value, 1) for value in boost_color],
        }
        self.report["checks"].append({"name": "drive_w", "passed": gauge_difference >= 0.01, "visual_difference": round(gauge_difference, 4)})
        if gauge_difference < 0.01:
            raise QAError("Holding W produced no detectable player gauge response", "drive_w")
        if not boost_visual:
            add_warning(self.report, "N was sent with W, but the boost bar color did not provide visual confirmation")

    def capture_pre_race_intro(self):
        for index in range(4):
            self.sleep(0.7)
            self.capture(f"06_pre_race_intro_{index + 1}")
        self.report["checks"].append({"name": "pre_race_intro_frames", "passed": True, "frames": 4})

    def capture_cameras(self):
        before_cockpit = self.grab()
        self.tap("C", VK_C)
        self.tap("C", VK_C)
        self.sleep(0.8)
        cockpit = self.capture("13_racing_cockpit")
        cockpit_difference = before_cockpit.mean_abs_diff(cockpit, (0.20, 0.25, 0.75, 0.70))
        _, cockpit_contrast = cockpit.luma_stats((0.32, 0.22, 0.68, 0.78))
        if cockpit_difference < 0.01 or not looks_like_hud(cockpit):
            raise QAError("Two C presses did not produce a visible cockpit-view change with HUD", "cockpit")
        if cockpit_contrast < 40.0:
            raise QAError("Cockpit center view appears obstructed by the driver or cockpit geometry", "cockpit")
        self.report["checks"].append({"name": "cockpit_camera", "passed": True, "expected_mode": "Chase + 2 camera cycles", "visual_difference": round(cockpit_difference, 4), "center_contrast": round(cockpit_contrast, 2)})

        self.tap("C", VK_C)
        self.tap("C", VK_C)
        self.tap("C", VK_C)
        self.sleep(0.8)
        chase = self.capture("14_racing_chase_final")
        chase_difference = cockpit.mean_abs_diff(chase, (0.20, 0.25, 0.75, 0.70))
        if chase_difference < 0.01 or not looks_like_hud(chase):
            raise QAError("Three C presses did not restore a visible chase view with HUD", "chase")
        self.report["checks"].append({"name": "chase_camera", "passed": True, "expected_mode": "Cockpit + 3 camera cycles", "visual_difference": round(chase_difference, 4)})

    def run(self):
        self.launch()
        self.find_window()
        self.verify_fullscreen("fullscreen_initial")
        self.wait_for("main_menu", looks_like_main_menu, 45, hint="The EXE was launched with -skipIntro.")
        self.capture("01_main_menu")

        self.set_chase_camera()
        self.click(MAIN_EXPEDITION, "MainMenu Expedition")
        self.wait_for("race_selection", looks_like_race_selection, 20)
        self.capture("03_race_selection")
        self.click(TRACK_WINTER, "RaceSelection winter_departure")
        self.click(MODE_CIRCUIT, "RaceSelection Circuit")
        self.sleep(0.4)
        if not is_brass(self.grab().mean_color((0.055, 0.235, 0.220, 0.285))):
            raise QAError("Circuit mode button did not become selected", "race_mode")
        self.capture("04_race_selection_configured")
        self.click(SELECTION_START, "RaceSelection Start")
        self.wait_for("pre_race", looks_like_pre_race, 45, hint="Start may be disabled if no working vehicle is selected.")
        self.capture("05_pre_race")

        self.adjust_controls()
        self.click(PRE_RACE_START, "PreRace Start")
        self.capture_pre_race_intro()
        self.wait_for("story", looks_like_story, 60, hint="PreRace always clears SkipRaceStory before loading the race.")
        self.capture("09_story")
        self.click(STORY_SKIP, "Story Skip")
        story_skip_time = time.monotonic()
        countdown = None
        countdown_deadline = min(self.deadline, time.monotonic() + 8)
        while time.monotonic() < countdown_deadline:
            frame = self.grab()
            if looks_like_countdown(frame):
                countdown = frame
                self.mark("countdown")
                break
            time.sleep(0.1)
        if countdown is not None:
            self.save_frame(countdown, "10_countdown")
        else:
            add_warning(self.report, "Countdown frame was not captured; continuing after the fixed countdown interval.")
            remaining = max(0.0, 4.3 - (time.monotonic() - story_skip_time))
            self.sleep(remaining)
            self.save_frame(self.grab(), "10_race_start")
            self.mark("countdown_elapsed")
        self.wait_for_racing(story_skip_time)
        self.capture("11_racing_chase")
        self.verify_fullscreen("fullscreen_final")

        self.drive_and_boost()
        self.capture_cameras()
        self.verify_fullscreen("fullscreen_complete")
        self.mark("qa_complete")

    def cleanup(self):
        if self.process is None:
            return
        code = self.process.poll()
        if code is None:
            self.report["process"]["terminated_by_qa"] = True
            try:
                self.process.terminate()
                self.process.wait(timeout=5)
            except subprocess.TimeoutExpired:
                self.report["process"]["kill_required"] = True
                self.process.kill()
                self.process.wait(timeout=5)
            except Exception as exc:
                add_error(self.report, "process_cleanup", exc)
        self.report["process"]["exit_code"] = self.process.poll()
        self.report["process"]["termination_scope"] = "Only the Popen process launched by this QA run"


def positive_timeout(value):
    timeout = float(value)
    if not math.isfinite(timeout) or timeout <= 0:
        raise argparse.ArgumentTypeError("timeout must be a finite number greater than zero")
    return timeout


def write_report(path, report):
    with tempfile.NamedTemporaryFile("w", encoding="utf-8", dir=str(path.parent), prefix=".qa_report_", suffix=".tmp", delete=False) as stream:
        temporary = Path(stream.name)
        json.dump(report, stream, indent=2, ensure_ascii=False)
        stream.write("\n")
    os.replace(temporary, path)


def preflight_release(exe):
    problems = []
    if not exe.is_file() or exe.stat().st_size == 0:
        problems.append(f"missing or empty executable: {exe}")
    data = exe.parent / "RussoBaltTheRoad_Data"
    if not data.is_dir() or not any(data.iterdir()):
        problems.append(f"missing or empty Data folder: {data}")
    player = exe.parent / "UnityPlayer.dll"
    if not player.is_file() or player.stat().st_size == 0:
        problems.append(f"missing or empty UnityPlayer.dll: {player}")
    if problems:
        raise QAError("Incomplete standalone release:\n- " + "\n- ".join(problems), "preflight")


def main():
    root = Path(__file__).resolve().parents[1]
    parser = argparse.ArgumentParser(description="Launch and visually smoke-test a built RussoBalt The Road standalone")
    parser.add_argument("--exe", type=Path, default=root / "Builds" / "RussoBaltTheRoad.exe")
    parser.add_argument("--output", type=Path, required=True, help="Preview root; a unique QA run folder is created inside it")
    parser.add_argument("--timeout", type=positive_timeout, default=240, help="Overall QA timeout in seconds (default: 240)")
    args = parser.parse_args()

    main_started = time.monotonic()
    exe = args.exe.expanduser().resolve()
    output = args.output.expanduser().resolve()
    report = {
        "schema_version": 1,
        "started_at_utc": utc_now(),
        "finished_at_utc": None,
        "duration_seconds": None,
        "command": {"exe": str(exe), "output": str(output), "timeout": args.timeout},
        "run_directory": None,
        "dependencies": {"pillow": {"available": False}},
        "process": {"launched": False, "pid": None, "terminated_by_qa": False},
        "window": None,
        "fullscreen": {"verified": False},
        "timings": {},
        "completed_stages": [],
        "screenshots": [],
        "inputs": [],
        "checks": [],
        "adjustments": {},
        "driving": {},
        "errors": [],
        "warnings": [],
        "success": False,
    }
    try:
        output.mkdir(parents=True, exist_ok=True)
        run_dir = output / f"standalone_{datetime.now(timezone.utc).strftime('%Y%m%dT%H%M%S_%fZ')}_{uuid.uuid4().hex[:8]}"
        run_dir.mkdir()
        report["run_directory"] = str(run_dir)
    except OSError as exc:
        print(f"ERROR: Unable to create QA output folder: {exc}", file=sys.stderr)
        return 1

    qa = None
    try:
        if os.name != "nt":
            raise QAError("Standalone QA requires Windows user32/gdi32", "platform")
        preflight_release(exe)
        try:
            from PIL import Image, __version__ as pillow_version
            report["dependencies"]["pillow"] = {"available": True, "version": pillow_version, "usage": "PNG encoding"}
        except (ImportError, OSError) as exc:
            add_warning(report, f"Pillow is unavailable ({exc}); using the stdlib PNG encoder and pixel sampling")
        api = WindowsAPI()
        report["dependencies"]["dpi_aware"] = api.dpi_aware
        qa = StandaloneQA(api, exe, run_dir, report, Image if report["dependencies"]["pillow"]["available"] else None, args.timeout)
        qa.run()
    except KeyboardInterrupt:
        add_error(report, "interrupted", QAError("QA interrupted by user", "interrupted"))
    except Exception as exc:
        add_error(report, getattr(exc, "stage", "standalone"), exc)
    finally:
        if qa is not None:
            qa.cleanup()
        report["finished_at_utc"] = utc_now()
        report["duration_seconds"] = round(time.monotonic() - main_started, 3)
        report["success"] = not report["errors"] and "qa_complete" in report["completed_stages"]
        report_path = run_dir / "qa_report.json"
        try:
            write_report(report_path, report)
        except OSError as exc:
            print(f"ERROR: Unable to save QA report: {exc}", file=sys.stderr)
            return 1

    print(f"QA report: {report_path}")
    print(f"Screenshots: {run_dir}")
    if report["success"]:
        print("Standalone QA passed: fullscreen/native window, race navigation, controls, driving and camera captures completed.")
        return 0
    for error in report["errors"]:
        print(f"ERROR [{error['stage']}]: {error['message']}", file=sys.stderr)
    return 1


if __name__ == "__main__":
    raise SystemExit(main())
