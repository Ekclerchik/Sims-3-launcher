import os, ssl, urllib.request

base = r"C:\Users\Ekcle\AppData\Local\Temp\opencode\ts3fix\src"
os.makedirs(base, exist_ok=True)
ctx = ssl._create_unverified_context()
files = [
    "config/config_store.cpp", "config/config_paths.cpp", "optimization.cpp",
    "qol.cpp", "qol.h", "settings.cpp", "settings.h", "main.cpp",
    "patch_system.h", "patches/README.md",
]
for rel in files:
    url = "https://raw.githubusercontent.com/sims3fiend/Sims3SettingsSetter/main/" + rel
    try:
        req = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0"})
        data = urllib.request.urlopen(req, context=ctx, timeout=30).read()
        out = os.path.join(base, rel.replace("/", "__"))
        open(out, "wb").write(data)
        print(rel, len(data))
    except Exception as e:
        print("FAIL", rel, e)
