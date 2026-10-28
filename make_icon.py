from pathlib import Path
from PIL import Image, ImageDraw

root = Path(__file__).parent
im = Image.new('RGBA', (256, 256))
d = ImageDraw.Draw(im)
d.rounded_rectangle((4, 4, 252, 252), radius=56, fill='#0f141e')
d.rounded_rectangle((38, 60, 218, 183), radius=14, fill='#183c3d', outline='#48dabc', width=12)
d.line((128, 186, 128, 212), fill='#48dabc', width=12)
d.rounded_rectangle((91, 207, 165, 219), radius=6, fill='#48dabc')
d.rounded_rectangle((107, 115, 153, 156), radius=8, fill='#48dabc')
d.arc((115, 93, 145, 132), 180, 360, fill='#48dabc', width=9)
d.ellipse((126, 129, 134, 138), fill='#0f141e')
im.save(root / 'MonitorLock.ico', sizes=[(16,16),(24,24),(32,32),(48,48),(64,64),(128,128),(256,256)])
