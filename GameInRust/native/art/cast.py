"""Dustline cast. Coordinates in millimetres from the eye line of the posed rig."""
import math, os
import bpy, bmesh
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
from math import sin, cos, pi, exp, sqrt

def rgb(n):
    return tuple(((i/255+.055)/1.055)**2.4 for i in (n>>16, n>>8 & 255, n&255))

def mix(a,b,t):
    return tuple(x+(y-x)*t for x,y in zip(a,b))

def sample(rows,z):
    for a,b in zip(rows,rows[1:]):
        if z<=b[0]: return mix(a[1:],b[1:],max(0,(z-a[0])/(b[0]-a[0])))
    return rows[-1][1:]

class Pieces:
    def __init__(self,lod):
        self.b=bmesh.new()
        self.col=self.b.verts.layers.float_color.new('Field')
        self.lod=lod

    def point(self,p,color):
        v=self.b.verts.new(Vector((.181,.049,1.705))+Vector(p)*.001)
        v[self.col]=(*(rgb(color) if isinstance(color,int) else color),1)
        return v

    def sheet(self,rows,loop=False,reverse=False):
        before=None
        for row in rows:
            now=[self.point(p,c) for p,c in row]
            if before:
                for i in range(len(now) if loop else len(now)-1):
                    j=(i+1)%len(now)
                    q=[before[i],before[j],now[j],now[i]]
                    self.b.faces.new(q[::-1] if reverse else q)
            before=now

    def wrap(self,rows,c,n=32):
        self.sheet([ [((x+w*sin(t),y-d*cos(t),z-slope*cos(t)),c)
                  for t in angles(n)] for x,y,z,w,d,slope in rows],True)

    def oval(self,p,r,c,n=12):
        self.wrap([(p[0],p[1],p[2]+r[2]*sin(t),r[0]*cos(t),r[1]*cos(t),0)
                   for t in [-1.569+i*3.138/(n//2) for i in range(n//2+1)]],c,n)

    def cord(self,path,r,c,n=6):
        rows=[]; axis=Vector((1,0,0))
        for i,p in enumerate(path):
            tangent=(Vector(path[min(i+1,len(path)-1)])-Vector(path[max(i-1,0)])).normalized()
            if abs(axis.dot(tangent))>.99: axis=tangent.orthogonal()
            v=tangent.cross(axis).normalized();axis=v.cross(tangent)
            size=r[i] if isinstance(r,list) else r
            rows.append([(Vector(p)+size*(axis*cos(a)+v*sin(a)),c) for a in angles(n)])
        self.sheet(rows,True)

    def box(self,p,r,c):
        m=Matrix.Translation(Vector((.181,.049,1.705))+Vector(p)*.001)@Matrix.Diagonal((*[v*.001 for v in r],1))
        for v in bmesh.ops.create_cube(self.b,size=1,matrix=m)['verts']: v[self.col]=(*rgb(c),1)

def angles(n):return [i*2*pi/n for i in range(n)]

# Jaw, cheekbones, temples and cranium. Values are width from centre, front and back.
PROFILE=[(-103,2,-61,-59),(-100,20,-81,-30),(-95,34,-90,0),(-85,46,-94,28),
 (-77,52,-92,43),(-68,56,-93,54),(-56,61,-94,70),(-44,67,-94,84),(-31,71,-94,96),
 (-20,75,-94,103),(-8,76,-92,108),(0,75,-91,110),(12,74,-95,111),
 (21,75,-96,110),(40,76,-93,108),(60,76,-87,102),(80,71,-75,94),
 (97,62,-56,79),(111,43,-31,57),(119,20,-6,37),(121,1,14,16)]

# Anchors in the original, unmodified portrait atlas. Eye line, nose, lips and chin
# are fitted individually so the same topology works at all three distances.
FACES={
    'tanya':(0xc28e74,0x36241e,.975,1.,948,257,381,465,582,180),
    'farah':(0xa46a4a,0x211914,1.01,1.12,326,877,1013,1095,1221,193),
    'elena':(0xd3a28b,0x594238,1.035,1.04,960,879,1010,1094,1223,191),
    'kestrel':(0xb78264,0x362a22,1.025,1.22,319,239,361,443,603,188),
}

def portrait(p,who,uv_name):
    skin,hair,wide,nose,cx,eyes,tip,lips,chin,span=FACES[who]
    def g(a,b): return exp(-a*a-b*b)
    def form(x,z):
        a=abs(x); eye=(a-32)/18; lid=z-(a-32)*.09
        return (7*g(eye,z/12)-4.5*g(eye,(z-14)/9)-4*g((a-43)/25,(z+20)/22)
               -4.5*g(eye,lid/6)-1.5*g(eye,(lid+6)/2)
               -nose*(13*g(a/10,(z+14)/27)+15*g(a/11,(z+32)/9)+6*g((a-11)/6,(z+36)/6))
               -5*g(a/24,(z+54)/16)-3*g(a/14,(z+84)/9)+2*g(a/12,(z+71)/4)
               -3*g(a/21,(z+54)/3)-4*g(a/19,(z+62)/4)+1.7*g(a/24,(z+58)/1.5))
    anchors=[(-103,chin,34),(-93,chin-24,83),(-78,chin-67,119),
             (-58,lips,156),(-38,tip,175),(0,eyes,186),(36,eyes-114,184),
             (65,eyes-187,165),(121,eyes-225,32)]
    jaw={'tanya':-.13,'farah':-.065,'elena':-.08,'kestrel':.04}[who]
    n=[112,68,40][p.lod];nz=[96,58,36][p.lod]
    uv=p.b.loops.layers.uv.new(uv_name)
    coords={};rows=[]
    for i in range(nz+1):
        z=-103+224*i/nz
        w,f,b=sample(PROFILE,z)
        w*=wide*(1+jaw*g(0,(z+70)/32))
        if who!='kestrel': w*=1-.13*g(0,(z+94)/14)+.04*g(0,(z+64)/17)
        v,edge=sample(anchors,z)
        row=[]
        for a in angles(n):
            x=w*sin(a);q=cos(a)
            y=(f+b)/2-(b-f)/2*q+form(x,z)*min(1,max(0,4*q))
            point=p.point((x,y,z),0xffffff)
            # Project the centre, then carry the temples round to the ears.
            lateral=min(1,abs(x)/max(1,w))
            factor=min(1,max(0,(lateral-.46)/.54))
            offset=min(abs(x)*span/64,edge)*(1-factor)+edge*lateral*factor
            if q<0: offset=edge*(1+.045*q)
            coords[point]=((cx+math.copysign(offset,x))/1254,1-v/1254)
            row.append(point)
        rows.append(row)
    for first,second in zip(rows,rows[1:]):
        for i in range(n):
            j=(i+1)%n
            face=p.b.faces.new([first[i],first[j],second[j],second[i]])
            for loop in face.loops:loop[uv].uv=coords[loop.vert]

def hairline(p,who,hair):
    hero=who=='kestrel';farah=who=='farah'; n=[56,36,24][p.lod]
    def lock(a,t):
        c=cos(a); side=sin(a)
        edge=63-30*(1-c)-85*min(1,max(0,(.66-c)*1.45))-5*cos(a*4+.7)*max(c,0)
        if who=='tanya': edge+=max(0,c)*(19+4*sin(5*a))
        if farah: edge-=max(0,c)*17
        # Carry the hair behind the ears to the nape.
        edge-=38*max(0,min(1,(.4-c)*2.5))
        z=edge+(131-edge)*t
        w,f,b=sample(PROFILE,max(-42,z-10))
        if z< -40: w*=1-.23*min(1,(-z-40)/50); b-=max(0,-z-40)*.4
        d=(b-f)*.5+6
        if who=='elena' or hero:
            w*=.86+.18*max(0,min(1,(.42-c)*2.5));d*=.88+.16*max(0,min(1,(.42-c)*2.5));z=min(z,76+(z-76)*.35)
        return ((w+6)*side,(f+b)*.5-d*c+2,z)
    p.sheet([[(lock(a,i/24),mix(rgb(hair),rgb(0x826250),.045*(1+sin(29*a+i*.44)))) for a in angles(n)] for i in range(25)],True)
    if not p.lod and (farah or who=='tanya'):
        for i,a in enumerate(angles(156)):
            turn=(.83 if who=='tanya' else -.28)+.08*sin(8*a)
            t0=.08*(1+sin(217*a))
            p.cord([lock(a+turn*t,t) for t in [t0+(1-t0)*j/17 for j in range(18)]],
                   .36+.14*cos(i*13),mix(rgb(hair),rgb(0xb9855c),.057+.052*sin(i*1.3)),4)
    if who=='tanya':
        p.oval((0,118,32),(46,40,43),hair,22)
        for side in [-1,1]:
            for i in range(6):
                p.cord([(side*57,-49,63),(side*66,-48,35),(side*69,-44,10),(side*(75-i),-34-i,-14),(side*(72-i),-39,-32-i*2)],[2,2,1.5,1,.18],hair)
    if farah:
        for i in range(9):
            p.oval(((-1)**i*6,108-i*2,-22-i*12),(25-i,19-i,19-i*.5),hair)
        p.wrap([(0,8,27,81,105,1),(0,8,32,87,111,2),(0,8,51,86,109,4),(0,8,56,79,107,5)],0x634438)
        p.wrap([(0,8,37,88,112,3),(0,8,42,88,112,3)],0xa96a42)
    if who=='elena':
        p.wrap([(0,9,34,83,107,-2),(0,8,45,87,110,-3),(0,7,68,85,103,0),(0,7,84,80,97,0),(0,8,99,72,86,0),(0,9,113,60,71,0),(0,12,126,43,51,0),(0,12,133,29,34,0),(0,14,137,1,1,0)],0x833936)
        p.wrap([(0,8,29,83,106,-3),(0,8,31,90,114,-3),(0,8,60,89,113,-4),(0,8,63,84,109,-4)],0x9b4540)
        for a in angles(56 if not p.lod else 20):
            p.cord([(90*sin(a),8-114*cos(a),31+3*cos(a)),(89*sin(a),8-113*cos(a),60+4*cos(a))],1.4,0x853b36,4)
        for s in [-1,1]:
            for i in range(8):
                p.cord([(s*73,-30+2*i,36),(s*76,-27+i,-14),(s*73,-26+2*i,-41),(s*(69+i),-23+3*i,-57-i*3)],[3.5,2.3,1.6,.16],mix(rgb(hair),rgb(0x978579),i*.054))
            p.cord([(s*(34+26*sin(a)), -111+7*sin(a), 16*cos(a)-2) for a in angles(24)+[0]],1.55,0x362b24)
            p.cord([(s*58,-105,3),(s*72,-49,6),(s*76,-3,2)],1.65,0x362b24)
        p.cord([(-9,-111,3),(0,-115,7),(9,-111,3)],1.6,0x362b24)
    if hero:
        # Weathered field cap with the project's amber falcon, clear of the eyes.
        p.wrap([(0,7,29,89,111,-4),(0,7,35,91,113,-4),(0,7,76,86,107,0),(0,8,111,67,82,0),(0,8,131,44,52,0),(0,8,139,1,1,0)],0x554e3b)
        p.sheet([[((u*77,-50-t*(118-48*u*u),37-14*u*u-t*4),0x464234)
                  for u in [i/15 for i in range(-15,16)]] for t in [0,.5,1]])
        p.cord([(u*77,-168+48*u*u,33-14*u*u) for u in [i/15 for i in range(-15,16)]],2.7,0x37352d)
        for a in angles(6):
            p.cord([(w*sin(a),8-d*cos(a),z) for w,d,z in [(92,114,36),(87,108,76),(68,83,111),(45,53,131),(2,2,140)]],1.5,0x383729)
        p.wrap([(0,7,32,92,114,-4),(0,7,38,92,114,-4)],0x3d3a2f)
        p.box((0,-105,65),(64,7,40),0x24251f)
        for coords in [[(-26,16),(18,8),(26,0),(12,4),(-4,2)], [(-4,2),(12,4),(26,0),(25,-6),(18,-2),(2,-5),(-26,-16)]]:
            p.b.faces.new([p.point((x,-109,z+65),0xe49e39) for x,z in coords[::-1]])
    if hero or who=='tanya':
        gear=0x4e4c3c if hero else 0x283039
        for s in [-1,1]:
            p.oval((s*87,0,-11),(21,39,48),0x1b1d1e)
            p.oval((s*103,0,-11),(18,36,47),gear)
            p.box((s*119,0,-11),(6,34,41),0x27292a)
            p.cord([(s*111,23,-2),(s*112,25,35),(s*98,23,58)],3,0x292c2d)
        p.cord([(101*cos(a),19,32+(115 if hero else 104)*sin(a)) for a in [i*pi/22 for i in range(23)]],7,0x272726)
        for s in [-1,1]:
            p.box((s*102,18,36),(14,22,31),gear)
            for z in (-20,-12,-4):p.box((s*123,0,z),(2,20,3),0x111212)
        p.cord([(109,-22,-26),(98,-64,-48),(59,-106,-58),(35,-118,-59)],2.6,0x252523)
        p.oval((33,-118,-59),(14,7,8),0x17191b)

def tailor(o,who):
    """Shape the cloth in the posed frame. Leave the skeleton and hand targets alone."""
    arm=o.find_armature()
    pose={g.index:arm.matrix_world@arm.pose.bones[g.name].matrix@arm.data.bones[g.name].matrix_local.inverted()@arm.matrix_world.inverted()@o.matrix_world
          for g in o.vertex_groups if g.name in arm.pose.bones}
    for v in o.data.vertices:
        weights=[g for g in v.groups if g.group in pose and g.weight>0]
        torso=sum(g.weight for g in weights if any(x in o.vertex_groups[g.group].name for x in ('Hips','Spine','Shoulder')))
        if torso<.001:continue
        transform=sum((pose[g.group]*g.weight for g in weights),Matrix.Diagonal((0,0,0,0)))
        at=transform@v.co
        waist=exp(-((at.z-1.15)/.18)**2)
        blend=torso*min(1,max(0,(at.z-.9)/.17))*min(1,max(0,(1.57-at.z)/.17))
        if who=='farah':blend*=.7
        at.x+=(.175-at.x)*(.095+.125*waist)*blend
        at.y+=(.06-at.y)*(.06+.14*waist)*blend
        v.co=transform.inverted()@at

def field_kit(o,who,lod,material,add):
    kit=Pieces(lod)
    # Sample the posed jacket, excluding the bent arms in the reference pose.
    bpy.context.view_layer.update()
    render=o.evaluated_get(bpy.context.evaluated_depsgraph_get())
    pos=[render.matrix_world@v.co for v in render.data.vertices]
    body={v.index for v in o.data.vertices if any(g.weight>.1 and ('Spine' in o.vertex_groups[g.group].name or 'Hips' in o.vertex_groups[g.group].name) for g in v.groups)}
    polys=[list(f.vertices) for f in o.data.polygons if all(i in body for i in f.vertices)]
    tree=BVHTree.FromPolygons(pos,polys)
    def on_cloth(x,z,back=False):
        hit=tree.ray_cast((.181+x*.001,.6 if back else -.5,1.705+z*.001),(0,-1 if back else 1,0))[0]
        if hit is None or (hit.y>.07) != back: return 125 if back else -75
        return hit.y*1000-49
    if who in ('tanya','elena'):
        # Front seam and two-way zip follow the spine through bends.
        zipline=[]
        for z in range(-638,-235,12):
            x=-6-(z+638)*.017
            zipline.append((x,on_cloth(x,z)-1,z))
        kit.cord(zipline,3.8,0x20272a if who=='tanya' else 0x585651)
        kit.cord([(x,y-3,z) for x,y,z in zipline],1.25,0x897e6d)
        trim=0x162228
        if who=='tanya':
            # Webbing and a shoulder radio on the analyst's left.
            for side in (-1,1):
                route=[(side*x-8,y,z) for x,y,z in [(96,-72,-550),(100,-88,-455),(111,-107,-370),(118,-98,-300),(127,-69,-227),(126,-24,-189),(128,54,-177),(127,131,-194),(119,182,-247),(103,201,-333),(98,181,-451),(98,146,-552)]]
                route=[(x,on_cloth(x,z,y>0)+(2 if y>0 else -2) if z<-222 else y,z) for x,y,z in route]
                kit.sheet([[((x+d,y,z),c) for d,c in [(-16,trim),(-13,0x4b514b),(-11,trim),(11,trim),(13,0x4b514b),(16,trim)]] for x,y,z in route])
                strap=on_cloth(side*103-8,-404)-6
                kit.box((side*103-8,strap,-404),(41,14,24),0x121815)
                kit.box((side*103-8,strap-8,-404),(31,3,11),0x464d4a)
            radio=on_cloth(102,-337)-8
            kit.box((102,radio,-337),(44,19,74),0x212628)
            for z in range(-349,-321,5):kit.box((102,radio-11,z),(32,4,2),0x090c0d)
            kit.box((110,radio-10,-314),(9,4,4),0xe89f27)
            kit.cord([(108,radio,-303),(110,-96,-270),(97,-76,-238),(92,-35,-184)],3,0x212628)
        else:
            # Research station pass and lanyard.
            for side in (-1,1):
                points=[(side*(1-t)*82-6,-225-t*208) for t in [i/14 for i in range(15)]]
                kit.cord([(x,on_cloth(x,z)-3,z) for x,z in points],3,0x513c35)
            badge=min(on_cloth(-5,z) for z in range(-500,-430,10))-5
            kit.box((-5,badge,-465),(58,7,82),0x313637)
            kit.box((-5,badge-5,-465),(52,3,73),0xd5d0b5)
            kit.box((-5,badge-7,-438),(52,2,12),0x963e30)
            kit.box((-16,badge-7,-463),(19,2,26),0x646c6b)
            for z in (-455,-461,-468,-489):kit.box((8,badge-7,z),(17,2,2),0x47423b)
    else:
        # Cloth identification tab on the armour.
        kit.box((-8,-145,-341),(118,9,34),0x37362c)
        for i in range(3):
            kit.box((-46+i*37,-151,-341),(31,3,16),0xb59555 if who=='kestrel' else 0x90432b)
    def follow(v):
        hit,_,index,_=tree.find_nearest(v)
        weights={}
        for i in polys[index]:
            for g in o.data.vertices[i].groups:
                name=o.vertex_groups[g.group].name
                weights[name]=weights.get(name,0)+g.weight/(.0001+(pos[i]-hit).length_squared)
        weights=dict(sorted(weights.items(),key=lambda item:-item[1])[:4])
        return {k:w/sum(weights.values()) for k,w in weights.items()}
    add(o,kit.b,material,follow)

def costume(o,who,add,material,face_material):
    lod=int(o.name[-1]);hero=who=='kestrel'
    keep={'Mil_Suit_R5'}
    if hero or who=='farah':keep.update(['Mil_Suit_R5_Puches','Mil_Suit_R5__Plate','Mil_Suit_Pads__R5'])
    b=bmesh.new();b.from_mesh(o.data)
    bmesh.ops.delete(b,geom=[f for f in b.faces if o.data.materials[f.material_index].name.split('.')[0] not in keep],context='FACES')
    b.to_mesh(o.data);b.free()
    if not hero:tailor(o,who)
    field=o.data.color_attributes.new(name='Field',type='FLOAT_COLOR',domain='POINT')
    for v in field.data:v.color=(1,1,1,1)
    face=Pieces(lod)
    uv_name=o.data.uv_layers[0].name
    portrait(face,who,uv_name)
    face_material.node_tree.nodes['UV Map'].uv_map=uv_name
    add(o,face.b,face_material,'Head_')
    skin,hair=FACES[who][:2]
    p=Pieces(lod)
    for side in [-1,1]:
        p.oval((side*74,1,-15),(9,15,27),skin)
        p.oval((side*80,-4,-15),(5,10,16),mix(rgb(skin),rgb(hair),.4))
    hairline(p,who,hair)
    if hero:
        bmesh.ops.triangulate(p.b,faces=[f for f in p.b.faces if len(f.verts)>4])
    add(o,p.b,material,'Head_')
    q=Pieces(lod)
    neck=57 if hero else 47
    q.wrap([(0,35,-265,68,70,0),(0,25,-150,neck+2,59,0),(0,18,-57,neck,57,0),(0,17,-28,neck,58,0)],mix(rgb(skin),rgb(0x392514),.38))
    cloth={'kestrel':0x85704e,'tanya':0x445660,'elena':0x707977,'farah':0x873e29}[who]
    # One continuous fabric surface turns inward at the collar. Folds share
    # vertices so the material cannot break up when the neck rotates.
    rows=[]
    count=[96,48,28][lod]
    levels=[30,21,15][lod]
    for j in range(levels+1):
        t=j/levels
        row=[]
        for a in angles(count):
            wave=sin(a*3+4*t)+.55*sin(a*7-2*t)
            pleat=t*3.4+.18*sin(a*2+t*3)+.065*wave
            roll=sin(2*pi*pleat)
            crease=(1-roll)**3/8
            r=99-12*t+12*sin(t*pi)+4*wave+5*roll-5*crease
            z=-215+123*t-24*cos(a)+9*sin(a+t*2)+4*wave
            shade=.78+.15*roll-.32*crease+.04*sin(43*a+j*2.7)
            c=rgb(cloth)
            if who=='farah' and j in (levels-3,levels-6):
                c=rgb(0xdeb578 if sin(36*a+j)>0 else 0x53291e)
            row.append(((r*sin(a),20-(r+7)*cos(a),z),tuple(v*shade for v in c)))
        rows.append(row)
    for scale,drop in [(.96,3),(.84,0),(.45,-5)]:
        rows.append([((x*scale,20+(y-20)*scale,z+drop),tuple(v*scale for v in c)) for (x,y,z),c in rows[levels]])
    q.sheet(rows,True)
    add(o,q.b,material,'Neck_')
    field_kit(o,who,lod,material,add)

def build(who,add,plain,dress,cloth):
    uniform={'tanya':(0x334958,0x8b9da4),'farah':(0x423a2c,0x9e8a67),'elena':(0x606a74,0xd1d7d4),'kestrel':(0x68573e,0xd7c8a5)}[who]
    dress({'Mil_Suit_R5':cloth(rgb(uniform[0]),rgb(uniform[1])),
           'Mil_Suit_R5__Plate':cloth(rgb(0x272923),rgb(0x71664f)),
           'Mil_Suit_R5_Puches':cloth(rgb(0x272722),rgb(0x635841))})
    m=plain('Field kit',0xffffff,.68)
    tree=m.node_tree;v=tree.nodes.new('ShaderNodeVertexColor');v.layer_name='Field'
    tree.links.new(v.outputs['Color'],tree.nodes['Principled BSDF'].inputs['Base Color'])
    face=plain('Portrait',0xffffff,.73)
    tree=face.node_tree
    tex=tree.nodes.new('ShaderNodeTexImage')
    tex.image=bpy.data.images.load(os.path.join(os.path.dirname(__file__),'source','cast.png'))
    coords=tree.nodes.new('ShaderNodeUVMap')
    coords.name='UV Map'
    tree.links.new(coords.outputs['UV'],tex.inputs['Vector'])
    tree.links.new(tex.outputs['Color'],tree.nodes['Principled BSDF'].inputs['Base Color'])
    for o in [o for o in bpy.data.objects if o.name.startswith('soldier_lod')]:
        costume(o,who,add,m,face)
