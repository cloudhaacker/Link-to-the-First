from PIL import Image, ImageDraw, ImageFilter, ImageChops
S=1024
def grad(c0,c1):
    g=Image.linear_gradient('L').resize((S,S))
    return Image.composite(Image.new('RGB',(S,S),c1),Image.new('RGB',(S,S),c0),g)
def mask(f):
    m=Image.new('L',(S,S),0); f(ImageDraw.Draw(m)); return m
def bevel(im,m,w,hi,lo,a=200):
    up=ImageChops.subtract(m,ImageChops.offset(m,w,w)); dn=ImageChops.subtract(m,ImageChops.offset(m,-w,-w))
    im.paste(hi,(0,0),up.point(lambda v:v*a//255)); im.paste(lo,(0,0),dn.point(lambda v:v*a//255))
im=Image.new('RGBA',(S,S),(0,0,0,0))
t=mask(lambda d:d.rounded_rectangle((16,16,S-16,S-16),150,fill=255))
im.paste(grad((38,104,72),(9,34,34)),(0,0),t); bevel(im,t,12,(110,190,140),(4,16,18),150)
im.paste((255,214,110),(0,0),mask(lambda d:d.ellipse((150,130,874,854),fill=150)).filter(ImageFilter.GaussianBlur(110)))
# a chunky old shell of our own: rounded shoulders, a slightly narrower foot, real thickness
def shell(d):
    d.rounded_rectangle((132,112,868,640),92,fill=255); d.rectangle((132,300,868,770),fill=255)
    d.rounded_rectangle((132,700,868,800),26,fill=255); d.rounded_rectangle((196,760,804,868),18,fill=255)
body=mask(shell)
side=body.copy()
for k in range(1,33): side=ImageChops.lighter(side,ImageChops.offset(body,k,k))
sh=ImageChops.offset(side,20,26).filter(ImageFilter.GaussianBlur(20)); im.paste((0,0,0),(0,0),ImageChops.multiply(sh,t).point(lambda v:v*150//255))
im.paste((52,27,6),(0,0),side.filter(ImageFilter.MaxFilter(17)))
im.paste(grad((176,108,22),(104,56,8)),(0,0),side)
im.paste(grad((255,228,124),(206,134,28)),(0,0),body); bevel(im,body,16,(255,249,206),(146,84,14))
d=ImageDraw.Draw(im)
def groove(x0,y0,x1,y1):
    d.rounded_rectangle((x0,y0,x1,y1),7,fill=(142,82,12)); d.rounded_rectangle((x0,y1-1,x1,y1+6),3,fill=(255,241,172))
for k in range(7):        # finger grips on both sides
    y=330+k*52; groove(154,y,214,y+16); groove(786,y,846,y+16)
for x in (190,810):       # screws
    d.ellipse((x-22,206-22,x+22,206+22),fill=(142,82,12)); d.ellipse((x-17,206-17,x+17,206+17),fill=(236,178,66)); d.line((x-11,217,x+11,195),fill=(110,60,8),width=7)
d.rounded_rectangle((236,806,764,868),10,fill=(44,22,8))      # the opening, its contacts inside
for x in range(258,744,42): d.rectangle((x,820,x+24,868),fill=(226,158,48)); d.rectangle((x,820,x+6,868),fill=(255,232,146))
lab=mask(lambda d:d.rounded_rectangle((246,164,754,742),30,fill=255))
im.paste(grad((158,30,38),(72,8,24)),(0,0),lab)
stripe=ImageChops.multiply(mask(lambda d:d.rectangle((246,664,754,686),fill=255)),lab); im.paste((240,184,70),(0,0),stripe)
bevel(im,lab,12,(60,4,14),(255,230,150),225)
def I(g):
    P=[(376-g,226-g),(624+g,226-g),(624+g,308+g),(554+g,328+g),(554+g,522-g),(624+g,542-g),(624+g,624+g),(376-g,624+g),(376-g,542-g),(446-g,522-g),(446-g,328+g),(376-g,308+g)]
    return mask(lambda d:d.polygon(P,fill=255))
st=I(20); im.paste((0,0,0),(0,0),ImageChops.multiply(ImageChops.offset(st,8,12).filter(ImageFilter.GaussianBlur(8)),lab).point(lambda v:v*170//255))
im.paste((34,12,10),(0,0),st); n=I(0); im.paste(grad((255,255,240),(236,166,40)),(0,0),n); bevel(im,n,11,(255,255,255),(160,92,16),230)
sn=mask(lambda d:d.polygon([(132,470),(132,350),(370,112),(490,112)],fill=80)); im.paste((255,255,255),(0,0),ImageChops.multiply(sn,ImageChops.subtract(body,lab)))
im.resize((256,256),Image.LANCZOS).save("Package/icon.png")
