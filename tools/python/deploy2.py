import os, shutil, subprocess
src = r"C:\Users\Ekcle\AppData\Local\Temp\opencode\ts3fix\TS3FixLauncher.exe"
folder = r"C:\Users\Ekcle\Downloads\opencode\Sims-3 launcher"
dst = os.path.join(folder, "TS3FixLauncher.exe")
try:
    shutil.copy2(src, dst)
    print("copied", os.path.getsize(dst))
except Exception as e:
    print("COPY FAILED", e)
subprocess.run([dst, "--check"], cwd=folder, timeout=30, check=True)
out = os.path.join(folder, "TS3Fix_check.txt")
print(open(out, encoding="utf-8-sig").read())
os.remove(out)
old = os.path.join(os.environ.get("LOCALAPPDATA", ""), "TS3FixLauncher")
print("appdata recreated:", os.path.isdir(old))
print("folder:", sorted(os.listdir(folder)))
