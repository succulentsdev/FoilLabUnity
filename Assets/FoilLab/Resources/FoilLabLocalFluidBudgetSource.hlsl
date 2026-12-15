groupshared float2 LocalFluidSource[64];
RWStructuredBuffer<float2> _BudgetSource;

void AccumulateLocalFluidSource(uint2 cell, uint lane, float sourceHeight)
{
    LocalFluidSource[lane] = float2(max(0.0, sourceHeight), max(0.0, -sourceHeight));
    GroupMemoryBarrierWithGroupSync();

    [unroll]
    for (uint stride = 32; stride > 0; stride >>= 1)
    {
        if (lane < stride)
            LocalFluidSource[lane] += LocalFluidSource[lane + stride];
        GroupMemoryBarrierWithGroupSync();
    }

    if (lane == 0)
    {
        uint2 tile = cell / 8;
        uint index = tile.y * ((uint)_N >> 3) + tile.x;
        _BudgetSource[index] += LocalFluidSource[0];
    }
}
