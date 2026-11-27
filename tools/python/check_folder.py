import os, subprocess
folder = r"C:\Users\Ekcle\Downloads\opencode\Sims-3 launcher"
exe = os.path.join(folder, "TS3FixLauncher.exe")
subprocess.run([exe, "--check"], cwd=folder, timeout=30, check=True)
out = os.path.join(folder, "TS3Fix_check.txt")
print(open(out, encoding="utf-8-sig").read())
os.remove(out)
old = os.path.join(os.environ.get("LOCALAPPDATA", ""), "TS3FixLauncher")
print("appdata recreated:", os.path.isdir(old))
