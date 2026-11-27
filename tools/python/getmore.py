import os, ssl, urllib.request
base = r"C:\Users\Ekcle\AppData\Local\Temp\opencode\ts3fix\src"
ctx = ssl._create_unverified_context()
for rel in ["gui.cpp", "dllmain.cpp", "d3d9_hook.cpp", "version.h"]:
    url = "https://raw.githubusercontent.com/sims3fiend/Sims3SettingsSetter/main/" + rel
    req = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0"})
    data = urllib.request.urlopen(req, context=ctx, timeout=30).read()
    open(os.path.join(base, rel.replace("/", "__")), "wb").write(data)
    print(rel, len(data))
