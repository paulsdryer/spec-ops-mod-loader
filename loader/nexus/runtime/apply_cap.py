"""Place the cap fix on the verified stock core or on a previously staged weapon core."""
from pathlib import Path
import hashlib, shutil, sys
import game, stock, squad_cap

def run(root):
    root = Path(root).absolute()
    if root.resolve() != root or stock.STAGING not in root.parents:
        raise ValueError("A private loader stage is required.")
    path = root / game.COOK / 'SRGame.upk'
    if path.resolve() != path:
        raise ValueError("Linked stage paths are unsupported.")
    if not path.exists():
        source = stock.retail(path.name, False)
        path.parent.mkdir(exist_ok=True, parents=True)
        with source.open('rb') as src, path.open('xb') as dst:
            shutil.copyfileobj(src, dst, length=1048576)
        with path.open('rb') as f:
            if hashlib.file_digest(f,'sha1').hexdigest() != stock.retails[path.name][1]:
                raise ValueError("Original core changed during staging.")
    squad_cap.apply(path)
    return game.sha(path)

if __name__ == "__main__":
    print(run(sys.argv[1]))
