namespace PathSpike;

internal static class Shaders
{
    /// <summary>The quads of ways A and C. A's frame runs MaskPixel, C's CellPixel; each also fills solid quads, so a frame is one call.</summary>
    public const string Quads = """
        cbuffer Target : register(b0) { float2 toClip; float2 unused; };

        // The path the marked quads are cut by. Mask: its first pixel, the page's texel there, its size. Grid: the path's position, its
        // units per pixel, the first row of the grid; the grid's origin, columns, and rows.
        cbuffer Clip : register(b1) { float4 clipPlace; float4 clipGrid; };
        Texture2D<float> page : register(t0);
        Buffer<float4> lines : register(t1);
        Texture2D<float4> layer : register(t3);
        Buffer<float4> grid : register(t4);

        struct Input
        {
            float4 edges : EDGES;
            float4 aux : AUX;
            uint4 data : DATA;
            uint corner : SV_VertexID;
        };

        struct Varying
        {
            float4 position : SV_Position;
            nointerpolation float4 color : COLOR;
            nointerpolation float4 aux : AUX;
            nointerpolation float2 origin : ORIGIN;
            nointerpolation uint3 data : DATA;
        };

        Varying QuadVertex(Input input)
        {
            Varying o;
            float2 at = float2((input.corner & 1) ? input.edges.z : input.edges.x, (input.corner & 2) ? input.edges.w : input.edges.y);
            o.position = float4(at.x * toClip.x - 1, 1 - at.y * toClip.y, 0, 1);
            uint c = input.data.x;
            o.color = float4(c & 255, (c >> 8) & 255, (c >> 16) & 255, c >> 24) / 255.0;
            o.aux = input.aux;
            o.origin = input.edges.xy;
            o.data = input.data.yzw;
            return o;
        }

        // 16: cut by the clip's path. 32: the color is the layer's.
        float4 Shade(Varying i, float coverage)
        {
            float4 color = i.data.x & 32 ? layer.Load(int3(i.position.xy, 0)) : i.color;
            return float4(color.rgb, color.a * coverage);
        }

        float4 MaskPixel(Varying i) : SV_Target
        {
            float coverage = 1;
            if ((i.data.x & 15) == 1)
            {
                coverage = page.Load(int3(i.aux.xy + (i.position.xy - i.origin), 0));
            }

            if (i.data.x & 16)
            {
                float2 at = i.position.xy - clipPlace.xy;
                coverage *= all(at >= 0) && all(at < clipGrid.xy) ? page.Load(int3(at + clipPlace.zw, 0)) : 0;
            }

            return Shade(i, coverage);
        }

        // The integral of clamp(v, 0, 1) from 0 to u.
        float H(float u) { return u <= 0 ? 0 : (u < 1 ? u * u * 0.5 : u - 0.5); }

        #if SAMPLES
        // One point in each of SAMPLES rows and columns of the pixel: the rows in order, the columns in the order of reversed bits.
        static const float4 columns[8] =
        {
            float4(0, 8, 4, 12), float4(2, 10, 6, 14), float4(1, 9, 5, 13), float4(3, 11, 7, 15),
            float4(0.5, 8.5, 4.5, 12.5), float4(2.5, 10.5, 6.5, 14.5), float4(1.5, 9.5, 5.5, 13.5), float4(3.5, 11.5, 7.5, 15.5),
        };
        #endif

        // The coverage of the pixel whose top left corner is given, from the lines of its cell.
        float CellCoverage(float2 corner, float unit, float left, uint start, uint count, int backdrop)
        {
            float sum = backdrop;
            #if SAMPLES
            int4 windings[SAMPLES / 4];
            uint k;
            [unroll] for (k = 0; k < SAMPLES / 4; k++) { windings[k] = backdrop; }
            #endif
            [loop]
            for (uint n = 0; n < count; n++)
            {
                float4 s = lines.Load(start + n);

                // What the way down the left side crosses: the winding there drops where a line goes right, and rises where one goes left.
                bool enters = s.x == left && s.z > left;
                bool leaves = s.z == left && s.x > left;
                float2 a = (s.xy - corner) / unit;
                float2 b = (s.zw - corner) / unit;
                if (enters) { sum -= saturate(1 - a.y); }
                if (leaves) { sum += saturate(1 - b.y); }

                // The signed area to the right of the line, within the pixel.
                float y0 = saturate(a.y);
                float y1 = saturate(b.y);
                float slope = a.y != b.y ? (b.x - a.x) / (b.y - a.y) : 0;
                if (y0 != y1)
                {
                    float x0 = a.x + (y0 - a.y) * slope;
                    float x1 = a.x + (y1 - a.y) * slope;
                    float low = min(x0, x1);
                    float high = max(x0, x1);
                    float share = high - low > 0.001 ? (H(1 - low) - H(1 - high)) / (high - low) : saturate(1 - (low + high) * 0.5);
                    sum += (y1 - y0) * share;
                }

                #if SAMPLES
                [branch]
                if (y0 != y1 || enters || leaves)
                {
                    int turn = b.y > a.y ? 1 : -1;
                    [unroll]
                    for (k = 0; k < SAMPLES / 4; k++)
                    {
                        float4 y = (float4(0, 1, 2, 3) + 4 * k + 0.5) / SAMPLES;
                        float4 x = (columns[k] + 8.0 / SAMPLES) / 16;
                        int4 crossed = ((a.y <= y) != (b.y <= y)) && (a.x + (y - a.y) * slope < x);
                        windings[k] += turn * crossed;
                        if (enters) { windings[k] -= int4(y >= a.y); }
                        if (leaves) { windings[k] += int4(y >= b.y); }
                    }
                }
                #endif
            }

            float coverage = min(abs(sum), 1);
            #if SAMPLES
            // The sum is the coverage while the winding within the pixel stays in 0 and 1, or in 0 and -1; else the points count.
            int4 lowest = 0;
            int4 highest = 0;
            float inside = 0;
            [unroll]
            for (k = 0; k < SAMPLES / 4; k++)
            {
                lowest = min(lowest, windings[k]);
                highest = max(highest, windings[k]);
                inside += dot(float4(windings[k] != 0), 1);
            }

            int below = min(min(lowest.x, lowest.y), min(lowest.z, lowest.w));
            int above = max(max(highest.x, highest.y), max(highest.z, highest.w));
            if (above - below > 1) { coverage = inside / SAMPLES; }
            #endif
            return coverage;
        }

        // The coverage as a straight line has it today: half a pixel less the distance to the nearest piece, all in units of a pixel.
        float StrokeCoverage(float2 p, float unit, uint start, uint count)
        {
            float nearest = 1e9;
            float thin = 1;
            [loop]
            for (uint n = 0; n < count; n++)
            {
                float4 s = lines.Load(2 * (start + n));
                float4 more = lines.Load(2 * (start + n) + 1);
                float half0 = more.z / unit;
                float r = max(half0, 0.5);
                thin = saturate(2 * half0);
                float2 a = (s.xy - p) / unit;
                float2 b = (s.zw - p) / unit;
                float2 way = normalize(b - a);
                float before = dot(a, way);
                float after = -dot(b, way);
                float across = abs(dot(b, float2(-way.y, way.x)));
                float d = across - r;
                uint ends = (uint)more.w;
                if (before > 0) { d = ends & 1 ? max(d, before) : 1e9; }
                if (after > 0)
                {
                    d = max(d, after);
                    if (!(ends & 2))
                    {
                        d = 1e9;
                        float2 next = normalize(more.xy - s.zw);
                        if (dot(b, next) > 0)
                        {
                            // Outside the bend, between the two flat ends: the tip, or the straight cut past the limit.
                            float cosine = dot(way, next);
                            float tip = max(across, abs(dot(b, float2(-next.y, next.x))));
                            float2 middle = normalize(way - next + 1e-9);
                            float cut = abs(dot(b, middle)) - r * sqrt(saturate((1 + cosine) / 2));
                            d = (1 + cosine) * 8 >= 1 ? tip - r : max(tip - r, cut);
                        }
                    }
                }

                nearest = min(nearest, d);
            }

            return saturate(0.5 - nearest) * thin;
        }

        float4 CellPixel(Varying i) : SV_Target
        {
            float coverage = 1;
            if ((i.data.x & 15) == 2)
            {
                float2 corner = i.aux.xy + (i.position.xy - 0.5 - i.origin) * i.aux.z;
                coverage = CellCoverage(corner, i.aux.z, i.aux.w, i.data.y, i.data.z & 0xFFFF, int(i.data.z >> 16) - 32768);
            }

            #if STROKES
            if ((i.data.x & 15) == 3)
            {
                coverage = StrokeCoverage(i.aux.xy + (i.position.xy - i.origin) * i.aux.z, i.aux.z, i.data.y, i.data.z & 0xFFFF);
            }
            #endif

            [branch]
            if (i.data.x & 16)
            {
                float unit = clipPlace.z;
                float2 at = (i.position.xy - clipPlace.xy) * unit;
                float2 cell = floor((at - clipGrid.xy) / 16);
                float4 row = 0;
                if (all(cell >= 0) && all(cell < clipGrid.zw)) { row = grid.Load(int(cell.y * clipGrid.z + cell.x)); }
                float left = clipGrid.x + cell.x * 16 - 1;
                coverage *= row.y > 0 ? CellCoverage(at - 0.5 * unit, unit, left, uint(row.x), uint(row.y), int(row.z)) : min(abs(row.z), 1);
            }

            return Shade(i, coverage);
        }
        """;

    /// <summary>Way B: the corners of the fans and of the boxes, placed by their item's row.</summary>
    public const string Fans = """
        cbuffer Target : register(b0) { float2 toClip; float2 unused; };
        Buffer<float4> places : register(t2);

        struct Varying
        {
            float4 position : SV_Position;
            nointerpolation float4 color : COLOR;
        };

        Varying FanVertex(float3 corner : CORNER)
        {
            Varying o;
            float4 place = places.Load((int)corner.z);
            float2 at = corner.xy * place.z + place.xy;
            o.position = float4(at.x * toClip.x - 1, 1 - at.y * toClip.y, 0, 1);
            uint c = asuint(place.w);
            o.color = float4(c & 255, (c >> 8) & 255, (c >> 16) & 255, c >> 24) / 255.0;
            return o;
        }

        float4 FanPixel(Varying i) : SV_Target { return i.color; }
        """;
}
