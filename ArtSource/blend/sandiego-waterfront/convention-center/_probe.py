import sys, os, math; sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__)))); from sd_common import *
A = Anchor(32.70626,-117.16194)
th=math.radians(123); c,s=math.sin(th),math.cos(th)
def L(x,y): return (x*c-y*s, x*s+y*c)
print("local x,y -> dem; rows y from -120 to 0 step 8, cols x -320..320 step 40")
for y in range(-130,20,10):
    row=""
    for x in range(-320,321,40):
        e,n=L(x,y); w,h=dem(*A.latlon(e,n)); row+=(" ~~~ " if w else "%5.1f"%h)
    print("%5d"%y,row)
