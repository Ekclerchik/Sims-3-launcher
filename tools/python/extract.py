import os, zipfile, tarfile

base = r"C:\Users\Ekcle\AppData\Local\Temp\opencode\ts3fix"

with zipfile.ZipFile(os.path.join(base, "wininet-Win32.zip")) as z:
    print("ZIP:", z.namelist())
    for n in z.namelist():
        if n.lower().endswith(".dll"):
            data = z.read(n)
            out = os.path.join(base, "wininet.dll")
            with open(out, "wb") as f:
                f.write(data)
            print("wininet.dll", len(data))

with tarfile.open(os.path.join(base, "dxvk.tar.gz"), "r:gz") as t:
    names = [m for m in t.getmembers() if m.name.lower().endswith("d3d9.dll")]
    print("DXVK d3d9:", [m.name for m in names])
    m = [m for m in names if "/x32/" in m.name.replace("\\", "/")][0]
    data = t.extractfile(m).read()
    out = os.path.join(base, "d3d9.dll")
    with open(out, "wb") as f:
        f.write(data)
    print("d3d9.dll", len(data))

for fn in ["Sims3SettingsSetter.asi", "wininet.dll", "d3d9.dll"]:
    p = os.path.join(base, fn)
    print(fn, os.path.getsize(p) if os.path.exists(p) else "MISSING")
