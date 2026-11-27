import shutil, os
src = r"C:\Users\Ekcle\AppData\Local\Temp\opencode\ts3fix\TS3FixLauncher.exe"
dst = r"A:\SteamLibrary\steamapps\common\The Sims 3\TS3FixLauncher.exe"
print("src", os.path.exists(src), os.path.getsize(src) if os.path.exists(src) else "-")
print("dst dir", os.path.isdir(os.path.dirname(dst)))
shutil.copy2(src, dst)
print("copied", os.path.exists(dst), os.path.getsize(dst))
