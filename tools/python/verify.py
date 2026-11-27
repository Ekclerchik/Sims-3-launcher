p = r"C:\Users\Ekcle\AppData\Local\Temp\opencode\ts3fix\TS3FixLauncher.exe"
d = open(p, "rb").read()
print("size", len(d))
for s in [b"TS3Fix.Sims3SettingsSetter.asi", b"TS3Fix.wininet.dll", b"TS3Fix.d3d9.dll"]:
    print(s.decode(), s in d)
