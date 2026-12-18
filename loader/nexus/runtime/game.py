"""Shared package reader and campaign file conventions."""
import hashlib
import stock as npc
from stock import targets, original_header
import scarves
import fix
import skmesh
import skel_probe

DLC = 'SRGame/DLC/PCConsole/DLC1'
COOK = 'SRGame/CookedPCConsole'

def sha(path):
    with path.open('rb') as f:
        return hashlib.file_digest(f,'sha256').hexdigest()
