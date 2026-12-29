"""Build the signed updater's source edits from reviewed development trees."""
import datetime, difflib, io, json, struct, subprocess, sys, zipfile
from pathlib import Path

sources, archives = map(Path, sys.argv[1:])
rules = json.loads(Path("aero.json").read_bytes())

def layout(jar, out):
    with zipfile.ZipFile(jar) as z:
        print(len(z.infolist()), file=out)
        for entry in z.infolist():
            nested = entry.filename.endswith("1.3.1-port.2.jar")
            when = datetime.datetime(*entry.date_time).isoformat()
            if entry.extra:
                assert entry.extra[:5] == b"UT\x05\x00\x01" and len(entry.extra) == 9
                when = "@" + str(struct.unpack("<I", entry.extra[5:])[0] * 1000)
            print("nested" if nested else "file", when, entry.filename, file=out)
            if nested:
                layout(io.BytesIO(z.read(entry)), out)

def changes(project):
    root = sources / project
    with zipfile.ZipFile(archives / (project + ".zip")) as upstream:
        index = {x.filename.split("/",1)[1]: x for x in upstream.infolist() if not x.is_dir()}
        names = subprocess.check_output(["git","-C",str(root),"ls-files","-co","--exclude-standard","-z"]).decode().split("\0")
        edits = {}
        windows = []
        for name in sorted(names):
            if not name or name.startswith(("tools/","README")):
                continue
            original = upstream.read(index[name]) if name in index else b""
            local = (root / name).read_bytes()
            if original == local:
                continue
            if b"\r\n" in local:
                windows.append(name)
                local = local.replace(b"\r\n",b"\n")
            if local == original:
                continue
            assert name.endswith((".java",".gradle",".properties",".json")), name
            a = original.decode().split("\n")
            b = local.decode().split("\n")
            edits[name] = [[i,j,b[k:l]] for op,i,j,k,l in difflib.SequenceMatcher(None,a,b,autojunk=False).get_opcodes() if op!="equal"]
        print(project,len(edits),len(windows))
        return json.dumps(dict(windows=windows,edits=edits),ensure_ascii=False)

with zipfile.ZipFile("ports.zip","w",zipfile.ZIP_DEFLATED) as out:
    for project,mod in [("sable","sable"),("simulated","aeronautics_bundled")]:
        out.writestr(project+"-LICENSE.md",(sources/project/"LICENSE.md").read_bytes())
        out.writestr(project+".json",changes(project))
        jar = next(x["path"] for x in rules["files"] if x["id"]==mod)
        text = io.StringIO()
        layout(Path("../local")/Path(jar).name,text)
        out.writestr(project+".layout",text.getvalue())
