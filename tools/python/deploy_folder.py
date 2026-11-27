import os, shutil, subprocess
src = r"C:\Users\Ekcle\AppData\Local\Temp\opencode\ts3fix\TS3FixLauncher.exe"
folder = r"C:\Users\Ekcle\Downloads\opencode\Sims-3 launcher"
os.makedirs(folder, exist_ok=True)
dst = os.path.join(folder, "TS3FixLauncher.exe")
shutil.copy2(src, dst)
print("copied", dst, os.path.getsize(dst))

old = os.path.join(os.environ.get("LOCALAPPDATA", ""), "TS3FixLauncher")
print("old appdata exists", os.path.isdir(old))
if os.path.isdir(old):
    for root, dirs, files in os.walk(old):
        for f in files[:10]:
            print("  ", os.path.join(root, f))
