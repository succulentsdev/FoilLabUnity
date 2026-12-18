"""Shared frame helpers for the cda-nic-west build. Pipeline-local metres (E,N,z) == Astra's blend frame; web frame = Unity x0.7 frame."""
import json, math
AFF = dict(a=0.6879453043169791, b=-0.11970845903078725, c=-0.11927246494956756, d=-0.6900399266397664, tx=718.53907490974, tz=-204.97343002065034)
def web(E, N): return (AFF['a']*E + AFF['b']*N + AFF['tx'], AFF['c']*E + AFF['d']*N + AFF['tz'])
def local_from_web(wx, wz):
    a,b,c,d=AFF['a'],AFF['b'],AFF['c'],AFF['d']; det=a*d-b*c
    x=wx-AFF['tx']; z=wz-AFF['tz']
    return ((d*x-b*z)/det, (-c*x+a*z)/det)
