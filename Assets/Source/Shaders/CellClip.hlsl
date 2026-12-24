#ifndef PRESENTIMENT_CELL_CLIP
#define PRESENTIMENT_CELL_CLIP

// Keeps a renderer inside its own cell (see CellClip.cs), in the cell's shape. The renderer's
// user value is its cell's slot + 1, and 0 means it isn't in a cell. Include after URP's Core.hlsl.
float4 _CellRects[128]; // screen UV: xy = lower left, zw = upper right
sampler2D _CellShape;   // alpha over the cell's rect; white for a plain rectangle

// How much of the pixel the cell lets through; 1 for a renderer that is in no cell.
float CellAlpha(float2 screenUV)
{
    uint cell = unity_RendererUserValue;
    if (cell == 0) return 1;
    float4 rect = _CellRects[min(cell, 128u) - 1];
    float2 uv = (screenUV - rect.xy) / (rect.zw - rect.xy);
    if (any(uv < 0) || any(uv > 1)) return 0;
    return tex2Dlod(_CellShape, float4(uv, 0, 0)).a;
}

#endif
