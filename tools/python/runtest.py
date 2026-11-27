import subprocess, os
exe = r"A:\SteamLibrary\steamapps\common\The Sims 3\TS3FixLauncher.exe"
subprocess.run([exe, "--check"], cwd=os.path.dirname(exe), timeout=30, check=True)
out = os.path.join(os.path.dirname(exe), "TS3Fix_check.txt")
print(open(out, encoding="utf-8-sig").read())
os.remove(out)
print("check file removed")
