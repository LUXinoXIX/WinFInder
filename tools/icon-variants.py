"""Varianty ikony aplikácie na schválenie (A–D). Spustenie: python tools/icon-variants.py (Pillow)."""
import math, sys
sys.path.insert(0, "/home/user/winfinder/tools")
from PIL import Image, ImageDraw, ImageFilter, ImageFont
S=1024
def grad(top,bottom):
    img=Image.new("RGBA",(S,S)); d=ImageDraw.Draw(img)
    for y in range(S):
        t=y/(S-1); d.line([(0,y),(S,y)],fill=tuple(round(top[i]+(bottom[i]-top[i])*t) for i in range(4)))
    return img
def mask(box,r):
    m=Image.new("L",(S,S),0); ImageDraw.Draw(m).rounded_rectangle(box,radius=r,fill=255); return m
def shadow(icon,box,r):
    sh=Image.new("RGBA",(S,S),(0,0,0,0)); ImageDraw.Draw(sh).rounded_rectangle((box[0],box[1]+20,box[2],box[3]+20),radius=r,fill=(0,30,70,80))
    icon.alpha_composite(sh.filter(ImageFilter.GaussianBlur(26)))
def face(d,cx=512,cy=560,k=1.0,color=(255,255,255,255)):
    ew,eh=46*k,130*k; dx=109*k
    for x in (cx-dx,cx+dx): d.rounded_rectangle((x-ew/2,cy-110*k,x+ew/2,cy-110*k+eh),radius=ew/2,fill=color)
    rx,ry=182*k,145*k; top=cy-90*k; w=int(34*k)
    d.arc((cx-rx,top,cx+rx,top+2*ry),start=28,end=152,fill=color,width=w)
    ccx,ccy=cx,top+ry; rx2,ry2=rx-w/2,ry-w/2
    for a in (28,152):
        a=math.radians(a); px,py=ccx+rx2*math.cos(a),ccy+ry2*math.sin(a)
        d.ellipse((px-w/2,py-w/2,px+w/2,py+w/2),fill=color)
def controls(d,y,x0,color,k=1.0):
    d.line((x0,y,x0+40*k,y),fill=color,width=int(12*k))
    d.rectangle((x0+80*k,y-20*k,x0+120*k,y+20*k),outline=color,width=int(10*k))
    d.line((x0+162*k,y-20*k,x0+202*k,y+20*k),fill=color,width=int(12*k)); d.line((x0+162*k,y+20*k,x0+202*k,y-20*k),fill=color,width=int(12*k))

def A():  # okno je samotná ikona
    icon=Image.new("RGBA",(S,S),(0,0,0,0)); box=(80,96,944,928); r=150
    shadow(icon,box,r)
    icon.paste(grad((66,156,245,255),(0,90,184,255)),(0,0),mask(box,r))
    bar=Image.new("L",(S,S),0); b=ImageDraw.Draw(bar); b.rounded_rectangle(box,radius=r,fill=255); b.rectangle((0,box[1]+170,S,S),fill=0)
    icon.paste(grad((236,244,253,255),(214,230,248,255)),(0,0),bar)
    d=ImageDraw.Draw(icon); y=box[1]+85
    d.rounded_rectangle((150,y-20,380,y+20),radius=20,fill=(150,190,235,255)); controls(d,y,610,(0,103,192,255))
    face(d,cy=600); return icon
def B():  # modrý štvorec, tvár, bez titulku
    icon=Image.new("RGBA",(S,S),(0,0,0,0)); box=(80,80,944,944); r=200
    shadow(icon,box,r)
    icon.paste(grad((76,166,250,255),(0,84,178,255)),(0,0),mask(box,r))
    d=ImageDraw.Draw(icon)
    hl=Image.new("RGBA",(S,S),(0,0,0,0)); ImageDraw.Draw(hl).ellipse((-200,-700,1224,420),fill=(255,255,255,40))
    icon.alpha_composite(Image.composite(hl,Image.new("RGBA",(S,S),(0,0,0,0)),mask(box,r)))
    face(d,cy=560,k=1.15); return icon
def C():  # modrý priečinok s tvárou
    icon=Image.new("RGBA",(S,S),(0,0,0,0))
    back=Image.new("L",(S,S),0); bd=ImageDraw.Draw(back)
    bd.rounded_rectangle((90,170,470,330),radius=60,fill=255); bd.rounded_rectangle((90,240,934,880),radius=90,fill=255)
    sh=Image.new("RGBA",(S,S),(0,0,0,0)); sh.paste((0,30,70,80),(0,20),back); icon.alpha_composite(sh.filter(ImageFilter.GaussianBlur(26)))
    icon.paste(grad((40,120,215,255),(0,70,160,255)),(0,0),back)
    front=mask((90,320,934,880),90); icon.paste(grad((80,170,250,255),(0,100,200,255)),(0,0),front)
    d=ImageDraw.Draw(icon); face(d,cy=620,k=0.95); return icon
def D():  # tmavý podklad, modré okno
    icon=Image.new("RGBA",(S,S),(0,0,0,0)); box=(64,64,960,960); r=200
    shadow(icon,box,r)
    icon.paste(grad((44,52,66,255),(24,28,38,255)),(0,0),mask(box,r))
    win=(168,206,856,836)
    icon.paste(grad((70,160,245,255),(0,95,190,255)),(0,0),mask(win,64))
    bar=Image.new("L",(S,S),0); b=ImageDraw.Draw(bar); b.rounded_rectangle(win,radius=64,fill=255); b.rectangle((0,win[1]+128,S,S),fill=0)
    icon.paste(grad((232,242,253,255),(208,226,247,255)),(0,0),bar)
    d=ImageDraw.Draw(icon); y=win[1]+64
    d.rounded_rectangle((216,y-18,420,y+18),radius=18,fill=(150,190,235,255)); controls(d,y,600,(0,103,192,255))
    face(d,cy=560); return icon

V={"A":("Okno ako ikona",A()),"B":("Modrý štvorec",B()),"C":("Modrý priečinok",C()),"D":("Tmavý podklad",D())}
font=ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",30)
small=ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",20)
cell=360; sheet=Image.new("RGB",(cell*4,cell+260),"white"); dd=ImageDraw.Draw(sheet)
for n,(k,(name,img)) in enumerate(V.items()):
    pass
    x=n*cell; sheet.paste(img.resize((256,256),Image.LANCZOS),(x+52,20),img.resize((256,256),Image.LANCZOS))
    dd.text((x+20,290),f"{k}  {name}",fill="black",font=font)
    for j,(bg,fg) in enumerate([((243,243,243),"black"),((32,32,32),"white")]):
        y=340+j*80; dd.rectangle((x+20,y,x+cell-20,y+70),fill=bg)
        for m,sz in enumerate((48,32,24,16)):
            ic=img.resize((sz,sz),Image.LANCZOS); px=x+36+m*72; sheet.paste(ic,(px,y+35-sz//2),ic)
sheet.save("design/icon-variants.png",optimize=True); print(sheet.size)
