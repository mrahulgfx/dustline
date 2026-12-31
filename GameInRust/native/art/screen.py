# The command screens of the mountain: coastlines, a grid and tracks, no words.
import math, random
from PIL import Image, ImageDraw, ImageFilter
random.seed(12); W,H=512,288; im=Image.new('RGB',(W,H),(3,12,20)); d=ImageDraw.Draw(im)
for x in range(0,W,32): d.line((x,0,x,H),fill=(6,34,48))
for y in range(0,H,32): d.line((0,y,W,y),fill=(6,34,48))
for cx,cy,r in ((120,110,70),(300,90,95),(420,210,60),(210,230,45)):
    ph=[random.uniform(0,6.28) for _ in range(5)]
    p=[(cx+r*1.3*(1+.28*sum(math.sin(k*(i/60*math.tau)+ph[k-2])/k for k in range(2,7)))*math.cos(i/60*math.tau),cy+r*(1+.28*sum(math.sin(k*(i/60*math.tau)+ph[k-2])/k for k in range(2,7)))*math.sin(i/60*math.tau)) for i in range(60)]
    d.polygon(p,fill=(7,44,58)); d.line(p+[p[0]],fill=(40,170,190),width=2)
pts=[(110,120),(250,70),(330,120),(410,205),(215,235)]
for a,b in zip(pts,pts[1:]): d.line((*a,*b),fill=(230,150,40),width=2)
for x,y in pts: d.ellipse((x-6,y-6,x+6,y+6),outline=(255,185,70),width=2); d.ellipse((x-2,y-2,x+2,y+2),fill=(255,210,120))
for r in (30,55): d.ellipse((330-r,120-r,330+r,120+r),outline=(200,70,40))
for i in range(26): h=random.randint(4,34); d.rectangle((400+i*4,20+34-h,402+i*4,54),fill=(50,190,200))
im=Image.blend(im,im.filter(ImageFilter.GaussianBlur(3)),.35); im.save('assets/textures/screen.png')
