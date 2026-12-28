"""Create a local static instance for WPF's non-variable font renderer."""
from pathlib import Path
from os import environ
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont

root = Path(__file__).resolve().parent.parent / ".swarm" / "fonts"
src = Path(environ["WINDIR"]) / "Fonts" / "NotoSansSC-VF.ttf"
root.mkdir(parents=True, exist_ok=True)
font = TTFont(src)
instantiateVariableFont(font, {"wght": 440}, inplace=True)
# Keep copyright, license and attribution, give the instance its own family.
for entry in font["name"].names:
    label = {1:"Swarm Sans SC", 2:"Regular", 3:"Swarm Sans SC Regular 1.0", 4:"Swarm Sans SC",
             6:"SwarmSansSC-Regular", 16:"Swarm Sans SC", 17:"Regular"}.get(entry.nameID)
    if label:
        entry.string = label.encode(entry.getEncoding())
font["OS/2"].usWeightClass = 400
font.save(root / "SwarmSansSC.ttf")
