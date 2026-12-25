"""Photographs the real Good Family app on a fresh simulator. Run by ios-screenshots.sh; standard library only."""
import hashlib
import http.client
import json
import os
import plistlib
import re
import struct
import subprocess
import time
import urllib.error
import urllib.request
from pathlib import Path

BUNDLE = "com.phillipfisher.goodfamily"
GROUP = "group.com.phillipfisher.goodgames"
SERVER = "http://127.0.0.1:4723"
ELEMENT = "element-6066-11e4-a52e-4f735466cecf"
LIST = Path("appstore/screenshots.json")
# Portrait sizes that App Store Connect accepts for the large iPhone and the 13-inch iPad, checked 24 December 2026.
DEVICES = {
    "iphone": (r"iPhone (\d+) Pro Max", {(1260, 2736), (1290, 2796), (1320, 2868)}),
    "ipad-13": (r"iPad (?:Air|Pro) 13-inch \(M(\d+)\)", {(2064, 2752), (2048, 2732)}),
}


def pick(kind, runtimes, sdk):
    """Every matching simulator, best first: the runtime of the selected Xcode, then the newest. Never another size."""
    pattern = DEVICES[kind][0]
    usable = [r for r in runtimes if r.get("isAvailable", True) and ".iOS-" in r["identifier"]]
    usable.sort(key=lambda r: (r["version"].startswith(sdk), [int(n) for n in r["version"].split(".")]), reverse=True)
    found = []
    for runtime in usable:
        models = [(int(m[1]), d) for d in runtime.get("supportedDeviceTypes", []) if (m := re.fullmatch(pattern, d["name"]))]
        found += [(runtime, d) for _, d in sorted(models, key=lambda m: (m[0], m[1]["name"]), reverse=True)]
    return found


def png_info(path):
    """Width, height and whether the file has an alpha channel."""
    head = Path(path).read_bytes()[:26]
    if head[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError(f"{path} is not a PNG file")
    width, height, _, color = struct.unpack(">IIBB", head[16:26])
    return width, height, color in (4, 6)


def describe(path, root):
    width, height, _ = png_info(path)
    return {"path": path.relative_to(root).as_posix(), "width": width, "height": height,
            "sha256": hashlib.sha256(path.read_bytes()).hexdigest()}


class Phone:
    def __init__(self, kind, out):
        self.kind, self.out = kind, out
        self.udid = self.session = self.appium = self.log = None
        (out / "raw").mkdir(parents=True, exist_ok=True)

    def simctl(self, *args, timeout=600):
        return subprocess.run(["xcrun", "simctl", *args], check=True, text=True, stdout=subprocess.PIPE, timeout=timeout).stdout.strip()

    def request(self, method, path, body=None, timeout=180):
        data = None if body is None else json.dumps(body).encode()
        call = urllib.request.Request(SERVER + path, data=data, method=method, headers={"Content-Type": "application/json"})
        try:
            with urllib.request.urlopen(call, timeout=timeout) as answer:
                return json.load(answer)["value"]
        except urllib.error.HTTPError as error:
            raise RuntimeError(error.read().decode()[:2000]) from error

    def wd(self, method, path, body=None):
        return self.request(method, f"/session/{self.session}{path}", body)

    def start(self):
        sdk = subprocess.check_output(["xcrun", "--sdk", "iphonesimulator", "--show-sdk-version"], text=True).strip()
        # The first answers on a cold machine can miss device types, so ask again before giving up.
        for _ in range(12):
            runtimes = json.loads(self.simctl("list", "runtimes", "-j"))["runtimes"]
            choices = pick(self.kind, runtimes, sdk)
            if choices:
                break
            time.sleep(10)
        for self.runtime, self.model in choices:
            try:
                self.udid = self.simctl("create", "Good Family Capture", self.model["identifier"], self.runtime["identifier"])
                break
            except subprocess.CalledProcessError:
                print("Not usable:", self.model["name"], self.runtime["version"], flush=True)
        if not self.udid:
            raise RuntimeError(f"This runner has no usable {self.kind} simulator. Runtimes: {[r['version'] for r in runtimes]}")
        print("Simulator:", self.model["name"], self.runtime["version"], flush=True)
        self.simctl("bootstatus", self.udid, "-b", timeout=900)
        self.simctl("status_bar", self.udid, "override", "--time", "9:41", "--dataNetwork", "wifi", "--wifiMode", "active",
                    "--wifiBars", "3", "--cellularMode", "active", "--cellularBars", "4", "--batteryState", "charged", "--batteryLevel", "100")
        self.simctl("ui", self.udid, "appearance", "light")
        self.simctl("install", self.udid, os.environ["APP_PATH"])
        container = self.simctl("get_app_container", self.udid, BUNDLE, GROUP)
        subprocess.run(["dotnet", os.environ["STORE_TOOL"], "seed", f"{container}/GoodFamily/family.db"], check=True)

        self.log = (self.out / "appium.log").open("w")
        self.appium = subprocess.Popen([os.environ["APPIUM_BIN"], "--address", "127.0.0.1", "--port", "4723"], stdout=self.log, stderr=subprocess.STDOUT)
        for _ in range(60):
            try:
                self.request("GET", "/status")
                break
            except OSError:
                time.sleep(1)
        else:
            raise RuntimeError("Appium did not start")
        wanted = {"platformName": "iOS", "appium:automationName": "XCUITest", "appium:udid": self.udid, "appium:bundleId": BUNDLE,
                  "appium:noReset": True, "appium:platformVersion": self.runtime["version"], "appium:deviceName": self.model["name"],
                  "appium:isHeadless": True, "appium:orientation": "PORTRAIT", "appium:skipSyncUiDialogTranslation": True,
                  "appium:newCommandTimeout": 300, "appium:wdaLaunchTimeout": 300000, "appium:wdaConnectionTimeout": 180000,
                  "appium:processArguments": {"args": ["-AppleLanguages", "(en-US)", "-AppleLocale", "en_US"]}}
        for attempt in range(3):  # The first session also builds the test driver and sometimes loses its connection.
            try:
                self.session = self.request("POST", "/session", {"capabilities": {"alwaysMatch": wanted, "firstMatch": [{}]}}, timeout=900)["sessionId"]
                break
            except (OSError, http.client.HTTPException, RuntimeError) as error:
                print(f"::warning::Session attempt {attempt + 1} failed: {error}", flush=True)
                if attempt == 2:
                    raise
                time.sleep(10)

    def stop(self):
        try:
            if self.session:
                self.request("DELETE", f"/session/{self.session}", timeout=30)
        except (OSError, http.client.HTTPException, RuntimeError) as error:
            print("Session did not close:", error, flush=True)
        finally:
            if self.appium:
                self.appium.terminate()
            if self.log:
                self.log.close()
            if self.udid:
                subprocess.run(["xcrun", "simctl", "shutdown", self.udid], check=False)
                subprocess.run(["xcrun", "simctl", "delete", self.udid], check=False)

    def find(self, name, *, visible=True, timeout=30, kind=None):
        """By accessibility ID or by the exact label."""
        text = json.dumps(name)
        query = f"(name == {text} OR label == {text})" + (" AND visible == 1" if visible else "") + (f" AND type == '{kind}'" if kind else "")
        end = time.monotonic() + timeout
        while True:
            found = self.wd("POST", "/elements", {"using": "-ios predicate string", "value": query})
            if found:
                return found[0][ELEMENT]
            if time.monotonic() > end:
                raise RuntimeError(f"Not on screen: {name}")
            time.sleep(.3)

    def rect(self, element):
        return self.wd("GET", f"/element/{element}/rect")

    def tap(self, name, **options):
        r = self.rect(self.find(name, **options))
        self.wd("POST", "/execute/sync", {"script": "mobile: tap", "args": [{"x": r["x"] + r["width"] / 2, "y": r["y"] + r["height"] / 2}]})

    def settle(self, name):
        """Waits until an element that just appeared has stopped moving."""
        element, last = self.find(name), None
        for _ in range(40):
            now = self.rect(element)
            if now == last:
                return now
            last = now
            time.sleep(.3)
        raise RuntimeError(f"Still moving: {name}")

    def scroll_to(self, name, top):
        """Drags until the element is at this distance from the top, or the page cannot scroll further."""
        window = self.wd("GET", "/window/rect")
        x = int(window["width"] / 2)
        last = None
        for _ in range(25):
            y = self.rect(self.find(name, visible=False))["y"]
            if abs(y - top) < 12 or (last is not None and abs(y - last) < 2):
                break
            last = y
            # Leaves room above and below for the header and the home indicator.
            step = max(-window["height"] * .5, min(window["height"] * .5, y - top))
            start = window["height"] * (.8 if step > 0 else .25)
            end = start - step - (10 if step > 0 else -10)  # The first points of a drag only start the scroll.
            finger = [{"type": "pointerMove", "duration": 0, "x": x, "y": int(start)}, {"type": "pointerDown", "button": 0},
                      {"type": "pause", "duration": 100}, {"type": "pointerMove", "duration": 700, "x": x, "y": int(end)},
                      {"type": "pause", "duration": 400}, {"type": "pointerUp", "button": 0}]  # Resting first avoids a fling.
            self.wd("POST", "/actions", {"actions": [{"type": "pointer", "id": "finger", "parameters": {"pointerType": "touch"}, "actions": finger}]})
            time.sleep(.5)
        self.settle(name)

    def shoot(self, screen, *must_show):
        for name in must_show:
            self.settle(name)
        path = self.out / "raw" / f"{screen}.png"
        self.simctl("io", self.udid, "screenshot", str(path))
        size = png_info(path)[:2]
        if size not in DEVICES[self.kind][1]:
            raise RuntimeError(f"{self.model['name']} gives {size}, which App Store Connect does not accept")
        print("Captured", screen, size, flush=True)

    def tour(self):
        self.shoot("01-family", "Your family", "member-Maya", "member-Grandpa", "add-member")
        self.tap("member-Maya")
        self.shoot("02-profile", "Edit profile", "change-avatar", "profile-name")
        self.hidden_pin()
        self.tap("change-avatar")
        self.shoot("03-avatars", "Choose an avatar", "avatar-panda", "avatar-fox")
        # The editor underneath has a Cancel button too; keep the picture that is already chosen.
        self.tap("avatar-panda")
        self.settle("change-avatar")
        self.scroll_to("Combined daily playtime", 150)
        self.shoot("04-limits", "Combined daily playtime", "Weekdays", "Weekends")
        self.scroll_to("Game access and limits", 150)
        self.shoot("05-games", "Game access and limits", "Good Pixel", "allow-good-pixel")
        self.scroll_to("extra-time", 400)
        self.tap("extra-time")
        self.shoot("06-extra-time", "Extra time today for Maya", "+15 min", "Close")
        self.tap("Close")
        self.settle("extra-time")
        self.tap("cancel-edit")
        try:
            self.tap("Discard", timeout=4)
        except RuntimeError:
            pass  # Nothing counted as changed.
        self.settle("family-pin-page")
        self.tap("family-pin-page")
        self.hidden_pin()
        self.shoot("07-family-pin", "save-family-pin")
        self.tap("Good Family", kind="XCUIElementTypeButton")
        self.settle("backup-page")
        self.tap("backup-page")
        self.shoot("08-backup", "export-backup", "import-backup")

    def hidden_pin(self):
        self.find("pin", kind="XCUIElementTypeSecureTextField")


def main():
    kind, out = os.environ["CAPTURE_DEVICE"], Path(os.environ["CAPTURE_DIR"]).resolve()
    if kind not in DEVICES:
        raise SystemExit(f"Unknown device: {kind}")
    screens = json.loads(LIST.read_text(encoding="utf-8"))["screens"]
    app = plistlib.loads((Path(os.environ["APP_PATH"]) / "Info.plist").read_bytes())
    report = {"complete": False, "app": app["CFBundleIdentifier"], "version": app["CFBundleShortVersionString"], "configuration": "Release",
              "sourceSha": subprocess.check_output(["git", "rev-parse", "HEAD"], text=True).strip(), "locale": "en-US",
              "orientation": "portrait", "device": kind, "screens": []}
    phone = Phone(kind, out)
    try:
        phone.start()
        phone.tour()
        subprocess.run(["dotnet", os.environ["STORE_TOOL"], "render", str(LIST), str(out / "raw"), str(out / "store")], check=True)
        for screen in screens:
            raw, store = out / "raw" / f"{screen['id']}.png", out / "store" / f"{screen['id']}.png"
            if png_info(store)[:2] != png_info(raw)[:2] or png_info(store)[2]:
                raise RuntimeError(f"{store.name} has the wrong size or is not opaque")
            report["screens"].append({**screen, "raw": describe(raw, out), "store": describe(store, out)})
        report["complete"] = True
    except BaseException as error:
        report["error"] = str(error)
        if phone.session:
            try:
                (out / "failure.xml").write_text(phone.wd("GET", "/source"), encoding="utf-8")
                phone.simctl("io", phone.udid, "screenshot", str(out / "failure.png"), timeout=60)
            except Exception as again:
                print("No diagnostics:", again, flush=True)
        raise
    finally:
        phone.stop()
        if phone.udid:
            report.update(model=phone.model["name"], modelId=phone.model["identifier"], runtime=phone.runtime["version"])
        (out / "capture.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
