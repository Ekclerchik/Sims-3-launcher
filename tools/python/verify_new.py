import os, subprocess
folder = r"C:\Users\Ekcle\Downloads\opencode\Sims-3 launcher"
exe = os.path.join(folder, "TS3FixLauncher.exe")
subprocess.run([exe, "--selftest"], cwd=folder, timeout=60, check=True)
print(open(os.path.join(folder, "TS3Fix_selftest.txt"), encoding="utf-8-sig").read())
subprocess.run([exe, "--check"], cwd=folder, timeout=30, check=True)
print(open(os.path.join(folder, "TS3Fix_check.txt"), encoding="utf-8-sig").read())
old = os.path.join(os.environ.get("LOCALAPPDATA", ""), "Temp", "opencode", "ts3fix")
print("old temp folder:", os.path.isdir(old))
oldapp = os.path.join(os.environ.get("LOCALAPPDATA", ""), "TS3FixLauncher")
print("appdata:", os.path.isdir(oldapp))
