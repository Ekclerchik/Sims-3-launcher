import os, ssl, urllib.request, zipfile, io
ctx = ssl._create_unverified_context()
base = r"C:\Users\Ekcle\AppData\Local\Temp\opencode\ts3fix"
url = "https://github.com/just-harry/tiny-ui-fix-for-ts3/releases/download/v1.5.3/tiny-ui-fix-for-ts3.zip"
req = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0"})
data = urllib.request.urlopen(req, context=ctx, timeout=60).read()
print("downloaded", len(data))
open(os.path.join(base, "tiny-ui-fix-for-ts3.zip"), "wb").write(data)
z = zipfile.ZipFile(io.BytesIO(data))
for n in z.namelist():
    print(n, z.getinfo(n).file_size)
    try:
        txt = z.read(n).decode("utf-8", "replace")
        if len(txt) < 8000:
            print("-----", n, "-----")
            print(txt[:8000])
    except Exception as e:
        print("  (binary)")
