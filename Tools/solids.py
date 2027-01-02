"""Makes solid what is drawn but could be walked through. First let the game find the places (folder of your choice):
GHOSTS=<folder> dotnet Tests/bin/Release/net10.0-windows/Dustline.Tests.dll supplies, then python Tools/solids.py <folder>.
Adds to Assets/Maps/<mission>/solid.txt, which the game reads beside the level's own boxes. Repeat until few are left."""
import sys
from pathlib import Path
MAPS = Path(__file__).resolve().parents[1] / 'Assets' / 'Maps'
for found in sorted(Path(sys.argv[1]).glob('*.txt')):
    cells = {}
    for line in found.read_text().splitlines():
        x, z, low, top = map(float, line.split()); k = (round(x * 4), round(z * 4)); cells[k] = (min(low, cells.get(k, (low,))[0]), max(top, cells.get(k, (0, 0))[1]))
    boxes = []
    while cells:
        # The longest row of neighbours from here, half a meter apart, along X or along Z.
        x, z = min(cells); rows = []
        for dx, dz in ((2, 0), (0, 2)):
            row = [(x, z)]
            while (n := (row[-1][0] + dx, row[-1][1] + dz)) in cells and abs(cells[n][0] - cells[row[0]][0]) < .5: row.append(n)
            rows.append(row)
        row = max(rows, key=len); low, top = min(cells[c][0] for c in row), max(cells[c][0] + cells[c][1] for c in row) + .25
        boxes.append((min(c[0] for c in row) / 4 - .26, low - .5, min(c[1] for c in row) / 4 - .26, max(c[0] for c in row) / 4 + .26, top, max(c[1] for c in row) / 4 + .26))
        for c in row: del cells[c]
    path = MAPS / found.stem / 'solid.txt'; old = path.read_text() if path.exists() else ''
    path.write_text(old + ''.join('box ' + ' '.join(f'{v:.2f}'.rstrip('0').rstrip('.') for v in b) + '\n' for b in boxes), newline='\n'); print(found.stem, len(boxes), 'boxes')
