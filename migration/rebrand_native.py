"""Prepare VCVH native edition from a pinned, permissively licensed source tree."""
import pathlib,re,shutil,struct,sys,zlib

source=pathlib.Path(sys.argv[1]).resolve()
dest=pathlib.Path(sys.argv[2]).resolve()
if dest.exists():raise SystemExit("Destination exists; refusing overwrite.")
dest.mkdir(parents=True)
for name in ("src","tests","scripts","docs","database.db","LICENSE","THIRD_PARTY_NOTICES.txt",".gitignore",".gitattributes",".editorconfig","Floowan.sln"):
    p=source/name
    if p.is_dir():shutil.copytree(p,dest/name,ignore=shutil.ignore_patterns("bin","obj","__pycache__",".git","user.db","backups"))
    else:shutil.copy2(p,dest/name)
old_url="https://github.com/AmidoriA/master-duel-modding"
new_url="https://github.com/dragon122177/STDIO-artistiCo"
# Legal files and historic project credits retain original names and URLs.
text_ext={".cs",".csproj",".sln",".xaml",".yaml",".yml",".py",".ps1",".md",".json",".html",".js",".ts",".css",".txt"}
for p in sorted(dest.rglob("*")):
    if not p.is_file() or p.suffix.lower() not in text_ext or any(x in p.name.lower() for x in ("license","notice")):continue
    try:s=p.read_text(encoding="utf-8-sig")
    except UnicodeError:continue
    original=s
    s=re.sub(r"Floowan(?!dereeze)", "VCVH", s)
    s=s.replace("Masterduel modding tool by AmidoriA","VCVH Studio Art")
    s=s.replace("github.com/AmidoriA/master-duel-modding","github.com/dragon122177/STDIO-artistiCo") if p.name in ("MainWindow.xaml","MainWindow.xaml.cs") else s
    if p.suffix.lower() in (".yaml",".yml") and p.parent.name=="locales":
        s=re.sub(r'(?m)^(\s{2}title:\s*).+$',lambda m:m[1]+'"VCVH Studio Art"' if "AmidoriA" in m[0] or "VCVH" in m[0] else m[0],s,count=1)
    if p.suffix==".csproj" and p.parent.name=="Floowan.Desktop":
        s=s.replace("<RootNamespace>VCVH.Desktop</RootNamespace>","<RootNamespace>VCVH.Desktop</RootNamespace>\n    <AssemblyName>VCVH-Studio-Art</AssemblyName>\n    <Product>VCVH Studio Art</Product>\n    <Company>VCVH</Company>")
        s=s.replace('<None Include="..\\..\\THIRD_PARTY_NOTICES.txt"', '<None Include="..\\..\\LICENSE" Link="LICENSE" CopyToOutputDirectory="PreserveNewest" CopyToPublishDirectory="PreserveNewest" />\n    <None Include="..\\..\\THIRD_PARTY_NOTICES.txt"')
    if s!=original:p.write_text(s,encoding="utf-8")
for p in sorted(dest.rglob("*"),key=lambda p:len(p.parts),reverse=True):
    if "Floowan" in p.name and "Floowandereeze" not in p.name:p.rename(p.with_name(p.name.replace("Floowan","VCVH")))
# New original, geometric icon; no reuse of previous visual branding.
def chunk(tag,data):
    return struct.pack(">I",len(data))+tag+data+struct.pack(">I",zlib.crc32(tag+data)&0xffffffff)
n=64
rows=[]
for y in range(n):
    row=bytearray()
    for x in range(n):
        bg=(20,29,41,255)
        # Draw V and H as two distinct geometric marks on a dark square.
        v=(10<=y<=46 and (abs(x-(12+(y-10)*0.25))<2.3 or abs(x-(30-(y-10)*0.25))<2.3))
        h=(38<=x<=42 and 13<=y<=46) or (52<=x<=56 and 13<=y<=46) or (38<=x<=56 and 27<=y<=31)
        row.extend((90,220,195,255) if v or h else bg)
    rows.append(b"\0"+row)
png=b"\x89PNG\r\n\x1a\n"+chunk(b"IHDR",struct.pack(">IIBBBBB",n,n,8,6,0,0,0))+chunk(b"IDAT",zlib.compress(b"".join(rows)))+chunk(b"IEND",b"")
assets=dest/"src"/"VCVH.Desktop"/"Assets"
(assets/"AppIcon.png").write_bytes(png)
(assets/"AppIcon.ico").write_bytes(struct.pack("<HHHBBBBHHII",0,1,1,n,n,0,0,1,32,len(png),22)+png)
(dest/"README.md").write_text("""# VCVH Studio Art — Native Edition

Windows .NET 8 / WPF edition of the studio. The existing functional application has
been adapted and rebranded; the original copyright and third-party notices are
preserved in LICENSE and THIRD_PARTY_NOTICES.txt.

Source baseline: https://github.com/AmidoriA/master-duel-modding/tree/39e79072951166c395d7cd166c530c0b84b552e3

Build: dotnet build VCVH.sln -c Release
Test: dotnet test VCVH.sln -c Release
Run: dotnet run --project src/VCVH.Desktop -c Release

This migration branch is not a validated production release. The existing Python
updater is not compatible with the native edition yet. Keep the release folder
together, including the catalog, class database, frames, locales and notices.
Do not migrate or delete existing user data automatically.
""",encoding="utf-8")
assert (dest/"VCVH.sln").is_file()
assert (dest/"src/VCVH.Desktop/VCVH.Desktop.csproj").is_file()
assert (dest/"LICENSE").read_bytes()==(source/"LICENSE").read_bytes()
assert (dest/"THIRD_PARTY_NOTICES.txt").read_bytes()==(source/"THIRD_PARTY_NOTICES.txt").read_bytes()
print("Native edition source prepared; original legal notices preserved.")
