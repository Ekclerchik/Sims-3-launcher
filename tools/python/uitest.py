import subprocess, time, os
exe = r"C:\Users\Ekcle\AppData\Local\Temp\opencode\ts3fix\TS3FixLauncher.exe"
p = subprocess.Popen([exe], cwd=os.path.dirname(exe))
time.sleep(2)
print("running", p.poll() is None)
if p.poll() is None:
    p.terminate()
    p.wait(timeout=5)
    print("terminated")
else:
    print("exit code", p.returncode)
