import os, shutil
old = os.path.join(os.environ.get("LOCALAPPDATA", ""), "TS3FixLauncher")
new = r"C:\Users\Ekcle\Downloads\opencode\Sims-3 launcher"
if os.path.isdir(old):
    for name in os.listdir(old):
        src = os.path.join(old, name)
        dst = os.path.join(new, name)
        if os.path.exists(dst):
            if os.path.isdir(src):
                for root, dirs, files in os.walk(src):
                    rel = os.path.relpath(root, src)
                    target = dst if rel == "." else os.path.join(dst, rel)
                    os.makedirs(target, exist_ok=True)
                    for f in files:
                        shutil.copy2(os.path.join(root, f), os.path.join(target, f))
            else:
                shutil.copy2(src, dst)
        else:
            shutil.move(src, dst)
    shutil.rmtree(old, ignore_errors=True)
    print("moved and removed", old)
else:
    print("nothing to move")
print("folder contents:", os.listdir(new))
