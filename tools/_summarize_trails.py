import json
with open(r"../statue_trails_summary.json", encoding="utf-8") as f:
    text = f.read()

# crude split on "###"
blocks = text.split("###")
for b in blocks[1:]:
    first = b.splitlines()[0].strip()
    print("===", first)
    for line in b.splitlines():
        s = line.strip()
        if s.startswith(("\"name\"", "localPos", "\"time\"", "alignment", "textureMode")):
            print("   ", s)
