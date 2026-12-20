"""Set Finder's initial DMG window and icon positions without opening Finder."""
from ds_store import DSStore
from pathlib import Path
from unicodedata import normalize
import sys

root = Path(sys.argv[1])
with DSStore.open(str(root / ".DS_Store"), "w+") as ds:
    ds["."]["bwsp"] = dict(WindowBounds="{{160, 160}, {560, 354}}",
        ShowSidebar=False, ShowToolbar=False, ShowStatusBar=False, ShowPathbar=False)
    ds["."]["vSrn"] = (b"long", 1)
    ds["."]["icvl"] = (b"type", b"icnv")
    ds["."]["icvp"] = dict(viewOptionsVersion=1, arrangeBy="none",
        iconSize=84.0, textSize=13.0, gridSpacing=100.0, labelOnBottom=True,
        showItemInfo=False, showIconPreview=True, backgroundType=0)
    for name, pos in [("DeskGrid.app", (134, 93)), ("Applications", (426, 93)),
                      ("首次打开说明.txt", (280, 242))]:
        ds[normalize("NFD", name)]["Iloc"] = pos
