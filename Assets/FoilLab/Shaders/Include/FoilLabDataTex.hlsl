#ifndef FOILLAB_DATATEX_INCLUDED
#define FOILLAB_DATATEX_INCLUDED

#define FL_DTEX_MASK 1023u
#define FL_DTEX_SHIFT 10u

#define FL_LOAD_F4(tex, idx) LOAD_TEXTURE2D_LOD(tex, int2((int)((idx) & FL_DTEX_MASK), (int)((idx) >> FL_DTEX_SHIFT)), 0)
#define FL_LOAD_MATRIX(tex, id) float4x4( \
    FL_LOAD_F4(tex, (id) * 4u), \
    FL_LOAD_F4(tex, (id) * 4u + 1u), \
    FL_LOAD_F4(tex, (id) * 4u + 2u), \
    FL_LOAD_F4(tex, (id) * 4u + 3u))

#endif
