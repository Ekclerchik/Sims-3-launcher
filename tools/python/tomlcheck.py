import tomllib
p = r"C:\Users\Ekcle\AppData\Local\Temp\opencode\ts3fix\SelfTest\User\S3SS\S3SS.toml"
with open(p, "rb") as f:
    d = tomllib.load(f)
print("OK", len(d["patches"]), "patches", d["qol"]["borderless_window"]["mode"])
