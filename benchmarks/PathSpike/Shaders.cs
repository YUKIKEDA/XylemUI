namespace PathSpike;

internal static class Shaders
{
    /// <summary>The quads of ways A and C. A's frame runs MaskPixel, C's CellPixel; each also fills solid quads, so a frame is one call.</summary>
    public const string Quads = """
        cbuffer Target : register(b0) { float2 toClip; float2 unused; };
        Texture2D<float> page : register(t0);
        Buffer<float4> lines : register(t1);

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

        float4 MaskPixel(Varying i) : SV_Target
        {
            float coverage = 1;
            if (i.data.x == 1)
            {
                coverage = page.Load(int3(i.aux.xy + (i.position.xy - i.origin), 0));
            }

            return float4(i.color.rgb, i.color.a * coverage);
        }

        // The integral of clamp(v, 0, 1) from 0 to u.
        float H(float u) { return u <= 0 ? 0 : (u < 1 ? u * u * 0.5 : u - 0.5); }

        float4 CellPixel(Varying i) : SV_Target
        {
            float coverage = 1;
            if (i.data.x == 2)
            {
                // In units of a pixel, from the pixel's top left corner.
                float unit = i.aux.z;
                float2 corner = i.aux.xy + (i.position.xy - 0.5 - i.origin) * unit;
                float left = i.aux.w;
                uint count = i.data.z & 0xFFFF;
                float sum = (float)((int)(i.data.z >> 16) - 0x8000);
                [loop]
                for (uint n = 0; n < count; n++)
                {
                    float4 s = lines.Load(i.data.y + n);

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
                    if (y0 != y1)
                    {
                        float slope = (b.x - a.x) / (b.y - a.y);
                        float x0 = a.x + (y0 - a.y) * slope;
                        float x1 = a.x + (y1 - a.y) * slope;
                        float low = min(x0, x1);
                        float high = max(x0, x1);
                        float share = high - low > 0.001 ? (H(1 - low) - H(1 - high)) / (high - low) : saturate(1 - (low + high) * 0.5);
                        sum += (y1 - y0) * share;
                    }
                }

                coverage = min(abs(sum), 1);
            }

            return float4(i.color.rgb, i.color.a * coverage);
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
