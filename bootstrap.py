"""One Windows entry point: prepare an isolated environment, then launch Studio."""
import argparse,subprocess,sys
from pathlib import Path

ROOT=Path(__file__).resolve().parent
SUPPORTED=((3,12),(3,13))
VERIFY_PYTHON="import sys,struct,tkinter; assert sys.version_info[:2] in ((3,12),(3,13)) and struct.calcsize('P')==8"
VERIFY_BASE="""import importlib.metadata as m
from pathlib import Path
for line in Path('requirements.txt').read_text(encoding='utf-8').splitlines():
    if line.strip() and not line.startswith('#'):
        name,pin=line.split('==',1)
        assert m.version(name)==pin, name
import PIL.Image, UnityPy, tkinter
"""

def invoke(python,*args,root=ROOT,quiet=False):
    return subprocess.run([str(python),*args],cwd=root,
        stdout=subprocess.DEVNULL if quiet else None,stderr=subprocess.DEVNULL if quiet else None).returncode

def ensure_environment(root=ROOT,host=None,run=invoke):
    root=Path(root).resolve()
    host=host or sys.executable
    env=root/".venv";python=env/"Scripts"/"python.exe"
    if not python.is_file():
        if env.exists():
            raise RuntimeError("Entorno incompleto: renombra .venv a .venv-backup y vuelve a abrir el BAT.")
        print("Preparando entorno local de Python...",flush=True)
        if run(host,"-m","venv",str(env),root=root)!=0:
            raise RuntimeError("No se pudo crear .venv. Conserva los archivos y revisa el error anterior.")
    if run(python,"-c",VERIFY_PYTHON,root=root,quiet=True)!=0:
        raise RuntimeError("Entorno incompatible: renombra .venv a .venv-backup y vuelve a abrir el BAT.")
    return python

def ensure_base(python,root=ROOT,run=invoke):
    if run(python,"-c",VERIFY_BASE,root=root,quiet=True)==0:return False
    print("Instalando o reparando dependencias...",flush=True)
    if run(python,"-m","pip","install","--only-binary=:all:","--no-binary=tpk-ar","-r","requirements.txt",root=root)!=0:
        raise RuntimeError("Fallo de instalacion. Revisa los mensajes de pip.")
    if run(python,"-c",VERIFY_BASE,root=root,quiet=True)!=0:
        raise RuntimeError("Las dependencias no superaron la comprobacion.")
    if run(python,"-m","pip","check",root=root)!=0:
        raise RuntimeError("Conflicto entre dependencias.")
    return True

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    mode=parser.add_mutually_exclusive_group()
    mode.add_argument("--check",action="store_true",help="Install/check without launching")
    mode.add_argument("--ai",action="store_true",help="Install optional ONNX dependencies, then launch")
    args=parser.parse_args()
    try:
        python=ensure_environment()
        changed=ensure_base(python)
        if args.ai:
            if invoke(python,"-m","pip","install","--only-binary=:all:","-r","requirements-ai.txt"):
                raise RuntimeError("Fallo instalando IA opcional.")
            if invoke(python,"-c","import onnxruntime,numpy"):
                raise RuntimeError("No se pudo importar ONNX Runtime.")
        if changed or args.check or args.ai:
            if invoke(python,"preflight.py",*(["--json"] if args.check else []))!=0:
                raise RuntimeError("El diagnostico de instalacion encontro errores.")
        if args.check:return 0
        return invoke(python,"studio.py")
    except (OSError,RuntimeError) as exc:
        print(str(exc),file=sys.stderr)
        return 1

if __name__=="__main__":raise SystemExit(main())
