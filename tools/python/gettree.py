import json, ssl, urllib.request
ctx = ssl._create_unverified_context()
req = urllib.request.Request("https://api.github.com/repos/sims3fiend/Sims3SettingsSetter/git/trees/main?recursive=1", headers={"User-Agent": "Mozilla/5.0"})
d = json.loads(urllib.request.urlopen(req, context=ctx, timeout=30).read())
for it in d["tree"]:
    p = it["path"]
    if p.endswith((".cpp", ".h")):
        print(p)
