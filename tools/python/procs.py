import subprocess
out = subprocess.run(["tasklist"], capture_output=True, text=True, encoding="cp866", errors="replace").stdout
for line in out.splitlines():
    if "TS3Fix" in line or "TS3" in line or "Sims3" in line:
        print(line)
