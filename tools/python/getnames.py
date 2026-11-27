import json, os, ssl, urllib.request

base = r"C:\Users\Ekcle\AppData\Local\Temp\opencode\ts3fix\patchsrc"
os.makedirs(base, exist_ok=True)
ctx = ssl._create_unverified_context()

def get(url):
    req = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0"})
    return urllib.request.urlopen(req, context=ctx, timeout=30).read()

items = json.loads(get("https://api.github.com/repos/sims3fiend/Sims3SettingsSetter/contents/patches").decode("utf-8"))
for it in items:
    if it["name"].endswith(".cpp"):
        data = get(it["download_url"])
        open(os.path.join(base, it["name"]), "wb").write(data)
        print(it["name"], len(data))
