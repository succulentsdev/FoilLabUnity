"""Shared Topaz (2015, Hoek/Holland Jachtbouw) J-class dimensions. Frame: +X bow, +Y up, +Z starboard, 1 unit = 1 m.
Origin: x=0 at mid-LOA, y=0 at keel bottom, z=0 on centreline. Waterline is y=DRAFT.
Sources/confidence: ArtSource/blend/j-class/TOPAZ_REF.md. Hull agent owns hull; deck/rig agents MUST use these fns."""
import math
LOA = 42.7; LWL = 28.0; BEAM = 6.8; DRAFT = 4.65
X_BOW = LOA / 2          # stem top at deck
X_STERN = -LOA / 2       # counter stern tip
WL_FWD = 14.0; WL_AFT = -14.0   # waterline ends (LWL 28.0, measured on the Hoek J8 profile drawing: 28.1 +-0.3; published 27.8)
DECK_Y_MID = 6.25        # deck edge amidships (~1.6 m freeboard, Topaz low flush sheer; bulwark sits on top)
def deck_y(x):
    """Sheer line height of deck edge: flat-ish aft, rising to the bow."""
    t = (x + 5.0) / (X_BOW + 5.0)
    return DECK_Y_MID + (0.72 * t * t if t > 0 else 0.35 * (t * t))
def deck_half_beam(x):
    """Deck-edge half breadth (m) at station x."""
    if x > X_BOW or x < X_STERN: return 0.0
    if x >= -2.0:
        u = (x + 2.0) / (X_BOW + 2.0); return BEAM / 2 * (1 - u ** 2.2)
    u = (-2.0 - x) / (-2.0 - X_STERN); return BEAM / 2 * (1 - 0.82 * u ** 1.6)
# Pivots (glTF x, y_up, z_stbd) -- rig agent finalises; keep names.
MAST_X = 3.5; BOOM_Y = DECK_Y_MID + 2.9
MAST_HEIGHT_ABOVE_DECK = 52.0   # low confidence estimate
BOOM_LENGTH = 19.5              # per Hoek J8 profile drawing (TOPAZ_COMPARE.md)
