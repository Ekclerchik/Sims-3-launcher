import shutil, os
src = r"C:\Users\Ekcle\AppData\Local\Temp\opencode\ts3fix\TS3FixLauncher.exe"
dst = r"A:\SteamLibrary\steamapps\common\The Sims 3\TS3FixLauncher_new.exe"
shutil.copy2(src, dst)
print("copied", os.path.getsize(dst))
