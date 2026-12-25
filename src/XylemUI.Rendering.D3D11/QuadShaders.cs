namespace XylemUI.Rendering.D3D11;

/// <summary>
/// The HLSL source of the quad shaders, compiled at run time by <c>D3DCompile</c> in this spike (design §5.2; compiling at build
/// time is roadmap row C0).
/// </summary>
/// <remarks>
/// <para>
/// Each instance is one quad; the vertex shader makes its four corners from <c>SV_VertexID</c> (a triangle strip of 4 vertices),
/// so there is no vertex buffer, only the instance buffer.
/// </para>
/// <para>
/// A glyph's quad lies on whole pixels and is as large as its coverage, so each pixel loads one texel of its atlas page
/// (<c>Load</c>, no filtering): the texel is the pixel's position less the quad's origin plus the glyph's origin in the page. The
/// coverage is corrected for the text's color with the gamma and contrast of Windows (<see cref="TextGamma"/>, design §5.0.3)
/// and scales the color's alpha (grayscale anti-aliasing). The output is premultiplied, for the blend state
/// <c>ONE, INV_SRC_ALPHA</c>.
/// </para>
/// <para>
/// The correction is GPUI's (Zed v1.24.3, <c>crates/gpui_windows/src/alpha_correction.hlsl</c>, function
/// <c>apply_contrast_and_gamma_correction</c>), adapted from Windows Terminal's <c>DWrite_GrayscaleBlend</c>
/// (<c>src/renderer/atlas/dwrite.hlsl</c> at commit 1283c0f; Copyright (c) Microsoft Corporation, MIT License). Windows Terminal
/// weighs the color 0.25, 0.5, 0.25 for the gamma correction; GPUI, and this shader, weigh it 0.30, 0.59, 0.11 for both steps.
/// The corrected coverage is clamped to 0..1, so that the premultiplied output stays in range.
/// </para>
/// <para>
/// A color glyph (roadmap row T6, the page's bit 30 set) loads its premultiplied color from the BGRA atlas and scales it by the
/// text's alpha only, with the same blend as the rest: the glyph's own colors are not corrected (design §5.0.3, "Color glyphs").
/// </para>
/// <para>
/// A ClearType glyph (roadmap row T2) loads red, green, and blue coverage from the RGBA atlas, swapped on a BGR monitor, and
/// corrects each channel with the channel of the color: GPUI's <c>apply_contrast_and_gamma_correction3</c> with its ClearType
/// contrast, and its fragment shader (<c>shaders.hlsl</c>, <c>subpixel_sprite_fragment</c>, lines 1194 to 1206). It writes the
/// color and the per-channel alpha as two outputs for the dual-source blend <c>SRC1_COLOR, INV_SRC1_COLOR</c>, which blends each
/// channel with its own alpha and does not write the target's alpha.
/// </para>
/// <para>
/// A rounded rectangle or a shadow (roadmap row R4, design §5.0, "Shapes, brushes, and shadows") reads its values from the shape
/// buffer, six rows from the instance's shape row, and its gradients from the brush buffer. The rounded rectangle's signed distance
/// and the shadow's blur are GPUI's (Zed v1.24.3, <c>crates/gpui_windows/src/shaders.hlsl</c>, <c>quad_sdf</c> lines 265 to 315,
/// <c>erf</c>, <c>blur_along_x</c>, and <c>gaussian</c> lines 229 to 248, <c>shadow_fragment</c> lines 913 to 953; Copyright
/// Zed Industries, Inc., Apache License 2.0): the blur integrates the rounded rectangle along x in closed form with an
/// approximation of erf, and along y with four samples within three standard deviations. An outer shadow is cut out under its
/// shape, as CSS's. The rounded rectangle's distance is the largest of the edges' and of the arcs of the corners whose square
/// holds the pixel (GPUI's while every radius fits half the shorter side), so that a radius may pass half a side once the display
/// list has scaled the radii as CSS does; the blur still cuts each radius at half the shorter side, as GPUI's. A border lies over
/// the fill. A gradient interpolates premultiplied colors, in sRGB or in Oklab (Björn Ottosson's matrices), and is dithered
/// with a triangular noise of one step of 8 bits.
/// </para>
/// <para>
/// An image (row IM1) samples its texture, premultiplied, with the sampler in <c>s0</c>: linear between the texels and between
/// the two nearest mipmaps (design §5.0.4, "Textures").
/// </para>
/// </remarks>
internal static class QuadShaders
{
    /// <summary>
    /// Gets the source, UTF-8.
    /// </summary>
    public static ReadOnlySpan<byte> Source =>
        """
            cbuffer Target : register(b0)
            {
                float2 InverseSize; float GrayscaleContrast; float ClearTypeContrast; float4 GammaRatios; float IsBgr; float Unused; float2 TargetOrigin;
            };
            Texture2DArray<float> Atlas : register(t0);
            Texture2DArray<float4> AtlasRgb : register(t1);
            Texture2DArray<float4> AtlasColor : register(t2);
            Buffer<float4> Shapes : register(t3);
            Buffer<float4> Brushes : register(t4);
            Texture2D<float4> Layer : register(t5);
            Buffer<float4> States : register(t6);
            Texture2D<float4> Image : register(t7);
            Buffer<float4> Edges : register(t8);
            SamplerState Trilinear : register(s0);
            // A shader compiled with FADED (D3D11Renderer's faded variants) takes the opacity of a group that gave it to its children
            // (row R4c): a shape multiplies its color by the opacity in its sixth row, and a gradient on a line or text by the instance
            // color's alpha. Without FADED the source is the shaders' of the lists without groups, compiled to the same code: a bool
            // parameter folded to false instead made the compiler order PS differently, and the shapes scene's GPU time 2 % longer.
            #ifdef FADED
            #define FADE(alpha) * (alpha)
            #else
            #define FADE(alpha)
            #endif
            struct VertexIn
            {
                float4 rect : RECT; uint color : COLOR; uint atlasOrigin : ATLAS; uint page : PAGE; uint shape : SHAPE; uint vertexId : SV_VertexID;
            };
            struct VertexOut { float4 position : SV_Position; float4 color : COLOR; nointerpolation int4 atlas : ATLAS; nointerpolation uint shape : SHAPE; };
            struct ClearTypeOut { float4 foreground : SV_Target0; float4 alpha : SV_Target1; };
            // A command inside a clip or a transform (row R4d) reads its state: StateRows rows from its state's index in States, as
            // D3D11Renderer.WriteState writes them. The vertex shader transforms the quad's corners, grown by a physical pixel. The
            // pixel shaders take the command's own position (`local`) for its distances, turn each into physical pixels along its own
            // direction (SpanAlong), and multiply by the coverage of the state's rectangle and of each rounded clip. The rectangle is taken by
            // the distance too: four SV_ClipDistance planes (GPUI's shaders.hlsl lines 111 to 115) made the GPU time of 100 clipped
            // cards 204 to 324 us against 118 to 174 us (frames --scopes rect). Shaders compiled without STATED read none of this:
            // the macros below expand to the code of the commands outside every state.
            struct StatedOut
            {
                float4 position : SV_Position; float4 color : COLOR; nointerpolation int4 atlas : ATLAS; nointerpolation uint shape : SHAPE;
                float2 local : LOCAL; nointerpolation float4 rect : QUAD; nointerpolation uint state : STATE; nointerpolation float texelScale : TEXEL;
            };
            #ifdef STATED
            static const uint StateRows = STATE_ROWS;
            // The transform the distances are in: what turns a distance's direction in it into its gradient in physical pixels (the
            // inverse, transposed), and the pixels between two vertical edges and two horizontal ones a unit apart.
            static float4 Normals = float4(1, 0, 0, 1);
            static float2 AxisSpans = 1;
            void TakeNormals(float4 normals)
            {
                Normals = normals;
                AxisSpans = 1 / float2(length(normals.xz), length(normals.yw));
            }
            void TakeTransform(float4 axes) { TakeNormals(float4(axes.w, -axes.y, -axes.z, axes.x) / (axes.x * axes.w - axes.y * axes.z)); }
            // A direction's gradient in physical pixels.
            float2 PixelNormal(float2 direction) { return float2(dot(direction, Normals.xy), dot(direction, Normals.zw)); }
            // The physical pixels a unit of distance spans along a direction, of any length: a transform with different scales in x and y
            // spans more in one than in the other, and an edge is one pixel wide in both (Issue #1886).
            float SpanAlong(float2 direction)
            {
                direction = any(direction != 0) ? direction : float2(1, 0);
                float2 normal = PixelNormal(direction);
                return sqrt(dot(direction, direction) / dot(normal, normal));
            }
            #define VS_OUT StatedOut
            #define AT(input) input.local
            #define ALONG(d, direction) ((d) * SpanAlong(direction))
            #define EDGES(d) ((d) * AxisSpans)
            #define STATE_BEGIN(input) float clip = BeginState(input);
            #define CLIPPED * clip
            #define GRAY_AT(input) GrayAt(input)
            #define RGB_AT(input) RgbAt(input)
            #define COLOR_AT(input) ColorAt(input)
            #define LAYER_TEXEL(input) int2(input.local - input.rect.xy)
            #else
            #define VS_OUT VertexOut
            #define AT(input) input.position.xy
            #define ALONG(d, direction) (d)
            #define EDGES(d) (d)
            #define STATE_BEGIN(input)
            #define CLIPPED
            #define GRAY_AT(input) Atlas.Load(int4(int2(input.position.xy) + input.atlas.xy, input.atlas.z, 0))
            #define RGB_AT(input) AtlasRgb.Load(int4(int2(input.position.xy) + input.atlas.xy, input.atlas.z, 0)).rgb
            #define COLOR_AT(input) AtlasColor.Load(int4(int2(input.position.xy) + input.atlas.xy, input.atlas.z, 0))
            #define LAYER_TEXEL(input) int2(input.position.xy) + input.atlas.xy
            #endif
            VertexOut VS(VertexIn input)
            {
                float2 corner = float2(input.vertexId & 1, input.vertexId >> 1);
                float2 pixel = input.rect.xy + corner * input.rect.zw;
                VertexOut output;
                output.position = float4(pixel.x * InverseSize.x * 2 - 1, 1 - pixel.y * InverseSize.y * 2, 0, 1);
                uint c = input.color;
                output.color = float4(c & 0xFF, (c >> 8) & 0xFF, (c >> 16) & 0xFF, c >> 24) / 255.0;
                int2 origin = int2(input.atlasOrigin & 0xFFFF, input.atlasOrigin >> 16) - int2(input.rect.xy);
                bool solid = input.page == 0xFFFFFFFF;
                bool color = !solid && (input.page & 0x40000000) != 0;
                output.atlas = int4(origin, solid ? -1 : int(input.page & 0x3FFFFFFF), color ? 1 : 0);
                output.shape = input.shape;
                return output;
            }
            float CornerRadius(float2 fromCenter, float4 radii)
            {
                return fromCenter.x < 0 ? (fromCenter.y < 0 ? radii.x : radii.w) : (fromCenter.y < 0 ? radii.y : radii.z);
            }
            // Where a pixel lies inside a corner's square (q > 0, q measured from the arc's center toward the corner), the distance to
            // the arc. A sharp corner (radius 0) keeps the distance to its edges. `mirror` turns q's direction into the rectangle's.
            float CornerArc(float d, float2 q, float radius, float2 mirror)
            {
                return all(q > 0) && radius > 0 ? max(d, ALONG(length(q) - radius, q * mirror)) : d;
            }
            // The signed distance to a rounded rectangle whose radii were scaled as CSS's (the two on a side never sum past it): the
            // largest of the distance to the edges and of the distances to the arcs of the corners whose square holds the pixel. The
            // two corners on a side cannot both hold it, so at most one diagonal pair (top-left and bottom-right, or top-right and
            // bottom-left) does: both of a pair can, when a radius passes half a side. While every radius fits half the shorter side,
            // this is GPUI's formula. It has no branch: a branch here, even one every pixel of a shape takes the same way, made the GPU
            // time of the shapes scene (frames --shapes) 6 to 10 % longer; this costs 5 % over the formula that cuts each radius at half.
            // Inside a state, it is in physical pixels, as every distance below.
            float RoundedRectDistance(float2 p, float4 rect, float4 radii)
            {
                float2 halfSize = rect.zw * 0.5;
                float2 fromCenter = p - (rect.xy + halfSize);
                float2 edge = EDGES(abs(fromCenter) - halfSize);
                float2 topLeft = -fromCenter - halfSize + radii.x;
                float2 bottomRight = fromCenter - halfSize + radii.z;
                bool falling = all(topLeft > 0) || all(bottomRight > 0);
                float2 first = falling ? topLeft : float2(fromCenter.x, -fromCenter.y) - halfSize + radii.y;
                float2 second = falling ? bottomRight : float2(-fromCenter.x, fromCenter.y) - halfSize + radii.w;
                float2 mirror = float2(1, falling ? 1 : -1);
                float d = CornerArc(max(edge.x, edge.y), first, falling ? radii.x : radii.y, mirror);
                return CornerArc(d, second, falling ? radii.z : radii.w, mirror);
            }
            float Coverage(float2 p, float4 rect, float4 radii) { return saturate(0.5 - RoundedRectDistance(p, rect, radii)); }
            float2 Erf(float2 x)
            {
                float2 s = sign(x);
                float2 a = abs(x);
                x = 1 + (0.278393 + (0.230389 + 0.078108 * (a * a)) * a) * a;
                x *= x;
                return s - s / (x * x);
            }
            float BlurAlongX(float x, float y, float sigma, float corner, float2 halfSize)
            {
                float delta = min(halfSize.y - corner - abs(y), 0);
                float curved = halfSize.x - corner + sqrt(max(0, corner * corner - delta * delta));
                float2 integral = 0.5 + 0.5 * Erf((x + float2(-curved, curved)) * (sqrt(0.5) / sigma));
                return integral.y - integral.x;
            }
            float Gaussian(float x, float sigma) { return exp(-(x * x) / (2 * sigma * sigma)) / (sqrt(2 * 3.14159265) * sigma); }
            float BlurredRect(float2 p, float4 rect, float4 radii, float sigma)
            {
                if (sigma <= 0) { return Coverage(p, rect, radii); }
                float2 halfSize = rect.zw * 0.5;
                float2 fromCenter = p - (rect.xy + halfSize);
                float corner = min(CornerRadius(fromCenter, radii), min(halfSize.x, halfSize.y));
                float low = fromCenter.y - halfSize.y;
                float high = fromCenter.y + halfSize.y;
                float start = clamp(-3 * sigma, low, high);
                float end = clamp(3 * sigma, low, high);
                float step = (end - start) / 4;
                float y = start + step * 0.5;
                float alpha = 0;
                for (int i = 0; i < 4; i++)
                {
                    alpha += BlurAlongX(fromCenter.x, fromCenter.y - y, sigma, corner, halfSize) * Gaussian(y, sigma) * step;
                    y += step;
                }
                return alpha;
            }
            float3 LinearToSrgb(float3 c) { return c <= 0.0031308 ? c * 12.92 : 1.055 * pow(max(c, 0), 1 / 2.4) - 0.055; }
            float3 OklabToLinear(float3 lab)
            {
                float l = lab.x + 0.3963377774 * lab.y + 0.2158037573 * lab.z;
                float m = lab.x - 0.1055613458 * lab.y - 0.0638541728 * lab.z;
                float s = lab.x - 0.0894841775 * lab.y - 1.2914855480 * lab.z;
                l = l * l * l; m = m * m * m; s = s * s * s;
                return float3(4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s,
                    -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s,
                    -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s);
            }
            float Noise(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }
            // A gradient's premultiplied sRGB color at p in box: header rows (kind, space, stops, angle) and (center, radius), then a
            // premultiplied color and an offset per stop.
            float4 GradientColor(int row, float2 p, float4 box)
            {
                float4 head = Brushes.Load(row);
                float4 shape = Brushes.Load(row + 1);
                int kind = int(head.x);
                int count = int(head.z);
                float2 center = box.xy + shape.xy * box.zw;
                float2 d = p - center;
                float t;
                if (kind == 0)
                {
                    float2 direction = float2(sin(head.w), -cos(head.w));
                    float length = abs(box.z * direction.x) + abs(box.w * direction.y);
                    t = dot(p - (box.xy + 0.5 * box.zw), direction) / length + 0.5;
                }
                else if (kind == 1)
                {
                    t = sqrt(dot(d, d)) / (shape.z * max(box.z, box.w));
                }
                else
                {
                    t = frac((atan2(d.x, -d.y) - head.w) / 6.28318531);
                }
                float4 previous = Brushes.Load(row + 2);
                float before = Brushes.Load(row + 3).x;
                float4 color = previous;
                if (t > before)
                {
                    color = Brushes.Load(row + 2 * count);
                    for (int i = 1; i < count; i++)
                    {
                        float4 next = Brushes.Load(row + 2 + 2 * i);
                        float at = Brushes.Load(row + 3 + 2 * i).x;
                        if (t < at)
                        {
                            color = lerp(previous, next, (t - before) / max(at - before, 1e-6));
                            break;
                        }
                        previous = next;
                        before = at;
                    }
                }
                if (head.y > 0.5 && color.a > 0)
                {
                    color = float4(LinearToSrgb(saturate(OklabToLinear(color.rgb / color.a))) * color.a, color.a);
                }
                float dither = (Noise(p) - Noise(p + 17.3)) / 255;
                return float4(clamp(color.rgb + dither * color.a, 0, color.a), color.a);
            }
            float4 Premultiply(float4 c) { return float4(c.rgb * c.a, c.a); }
            // The distance past the ends of a dash, `along` (> 0 beyond them) and `across` (from the middle of the line): a flat cap
            // ends at the end, a square one half the width past it, a round one is the disc of half the width around it. `beyond` and
            // `side` are the unit vectors the two are measured along.
            float CapDistance(float along, float across, float half, float cap, float2 beyond, float2 side)
            {
            #ifdef STATED
                beyond = PixelNormal(beyond);
                side = PixelNormal(side);
                float2 from = float2(max(along, 0), across != 0 ? across : 1e-6);
                float2 normal = from.x * beyond + from.y * side;
                float straight = max((abs(across) - half) / length(side), (along - (cap > 1.5 ? half : 0)) / length(beyond));
                float round = (length(from) - half) * sqrt(dot(from, from) / dot(normal, normal));
            #else
                float straight = max(abs(across) - half, along - (cap > 1.5 ? half : 0));
                float round = length(float2(max(along, 0), across)) - half;
            #endif
                return cap > 0.5 && cap < 1.5 ? round : straight;
            }
            // The dash k of a pattern (length `on`, period, offset) along a line of length `total`: where it starts and ends, cut to
            // the line. It is empty when it lies past the line, or has no length and a flat cap, which draws nothing.
            float2 DashSpan(float k, float on, float period, float offset, float total)
            {
                float start = k * period - offset;
                return float2(max(start, 0), min(start + on, total));
            }
            bool DashDrawn(float2 span, float cap) { return span.y > span.x || (span.y == span.x && cap > 0.5); }
            // A straight line with its caps and dashes. Only the dash at or before p (p taken within the line, so that past an end
            // it is the last or first dash) and the next one can be nearest: the dashes are alike, and their distance grows with
            // the distance along the line.
            float LineDistance(float2 p, float4 ends, float4 stroke, float4 more)
            {
                float2 a = ends.xy;
                float total = more.w;
                float2 u = total > 0 ? (ends.zw - a) / total : float2(1, 0);
                float s = dot(p - a, u);
                float2 side = float2(-u.y, u.x);
                float n = dot(p - a, side);
                float k = floor((clamp(s, 0, total) + more.x) / stroke.w);
                float2 first = DashSpan(k, stroke.z, stroke.w, more.x, total);
                float2 next = DashSpan(k + 1, stroke.z, stroke.w, more.x, total);
                float d1 = DashDrawn(first, stroke.y) ? CapDistance(max(first.x - s, s - first.y), n, stroke.x, stroke.y, first.x - s > s - first.y ? -u : u, side) : 1e9;
                float d2 = DashDrawn(next, stroke.y) ? CapDistance(max(next.x - s, s - next.y), n, stroke.x, stroke.y, next.x - s > s - next.y ? -u : u, side) : 1e9;
                return min(d1, d2);
            }
            // A dash of an arc between the lengths span.x and span.y from the arc's start: inside its angles, the distance across the
            // circle; past an end, the cap's distance in that end's frame (along the tangent beyond it, across along the radius).
            float ArcDashDistance(float2 p, float s, float n, float2 span, float start, float r, float4 stroke)
            {
                bool before = s < span.x;
                float at = start + (before ? span.x : span.y) / r;
                float2 radial = float2(sin(at), -cos(at));
                float2 tangent = (before ? -1 : 1) * float2(cos(at), sin(at));
                float2 fromEnd = p - r * radial;
                bool inside = s >= span.x && s <= span.y;
                float along = inside ? max(span.x - s, s - span.y) : dot(fromEnd, tangent);
                float across = inside ? n : dot(fromEnd, radial);
                float2 side = inside && n + r > 0 ? p / (n + r) : radial;
                float2 beyond = float2(-side.y, side.x) * (span.x - s > s - span.y ? -1 : 1);
                return DashDrawn(span, stroke.y) ? CapDistance(along, across, stroke.x, stroke.y, beyond, side) : 1e9;
            }
            float ArcDash(float2 q, float s, float n, float k, float r, float4 stroke, float4 more)
            {
                return ArcDashDistance(q, s, n, DashSpan(k, stroke.z, stroke.w, more.x, more.w), more.y, r, stroke);
            }
            // An arc of a circle with its caps and dashes: p's angle from the arc's start, taken in the turn centered on the arc's
            // middle, so that a point just before the start is before it and not near the end. A flat or square cap juts out
            // straight, past the circle, so outside the circle the dash before the nearest one can be nearer: three dashes count.
            // On a whole circle the first and the last dashes meet at the seam (the start), so they are also measured with p's angle
            // taken in the turn centered on the seam: the first from its start, the last from its end, a turn on. When both reach
            // the seam they are one dash across it, with no ends there; a circle without dashes is that one dash, a ring.
            float ArcDistance(float2 p, float4 circle, float4 stroke, float4 more)
            {
                float2 q = p - circle.xy;
                float r = circle.z;
                float total = more.w;
                float relative = atan2(q.x, -q.y) - more.y;
                float fromSeam = relative - 6.28318531 * floor((relative + 3.14159265) / 6.28318531);
                float middle = more.z * 0.5;
                relative -= 6.28318531 * floor((relative - middle + 3.14159265) / 6.28318531);
                float s = relative * r;
                float n = length(q) - r;
                float k = floor((clamp(s, 0, total) + more.x) / stroke.w);
                float d = min(ArcDash(q, s, n, k - 1, r, stroke, more), min(ArcDash(q, s, n, k, r, stroke, more), ArcDash(q, s, n, k + 1, r, stroke, more)));
                float seam = fromSeam * r;
                float first = floor(more.x / stroke.w);
                float last = floor((total + more.x) / stroke.w);
                float across = min(
                    min(ArcDash(q, seam, n, first, r, stroke, more), ArcDash(q, seam, n, first + 1, r, stroke, more)),
                    min(ArcDash(q, seam + total, n, last - 1, r, stroke, more), ArcDash(q, seam + total, n, last, r, stroke, more)));
                float2 firstSpan = DashSpan(first, stroke.z, stroke.w, more.x, total);
                float2 lastSpan = DashSpan(last, stroke.z, stroke.w, more.x, total);
                bool joined = firstSpan.x <= 0 && lastSpan.y >= total && firstSpan.y > firstSpan.x && lastSpan.y > lastSpan.x;
                float2 joinedSpan = float2(lastSpan.x - total, firstSpan.y);
                across = min(across, joined ? ArcDashDistance(q, seam, n, joinedSpan, more.y, r, stroke) : 1e9);
                return more.z > 6.2831 ? min(d, across) : d;
            }
            // The signed distance to an ellipse of radii ab around the origin: Inigo Quilez's iterative solver
            // (https://iquilezles.org/articles/ellipsedist, MIT License), whose Newton steps on the angle of the nearest point need
            // no branch. Five steps, as Flutter's uber_sdf.frag takes; they converge for an ellipse 100 times as wide as it is tall
            // (CurveRenderTests.Ellipse_HundredToOne_IsAtItsTrueDistance). `normal` is the ellipse's at the nearest point.
            float EllipseDistance(float2 p, float2 ab, out float2 normal)
            {
                float2 quadrant = p < 0 ? -1 : 1;
                p = abs(p);
                float2 q = ab * (p - ab);
                float2 cs = normalize(q.x < q.y ? float2(0.01, 1) : float2(1, 0.01));
                for (int i = 0; i < 5; i++)
                {
                    float2 u = ab * float2(cs.x, cs.y);
                    float2 v = ab * float2(-cs.y, cs.x);
                    float a = dot(p - u, v);
                    float c = dot(p - u, u) + dot(v, v);
                    float b = sqrt(max(c * c - a * a, 0));
                    // At the center of a circle every angle is nearest and c and a are both 0: the angle is kept, not
                    // divided by 0 into NaN (Issue #1172).
                    cs = c != 0 ? float2(cs.x * b - cs.y * a, cs.y * b + cs.x * a) / c : cs;
                }
                normal = cs * ab.yx * quadrant;
                float d = ALONG(length(p - ab * cs), normal);
                return dot(p / ab, p / ab) > 1 ? d : -d;
            }
            // A sector of a circle: Inigo Quilez's pie (MIT License) in the frame whose y runs through the sector's middle.
            float SectorDistance(float2 p, float4 circle, float4 more)
            {
                float middle = more.y + more.z * 0.5;
                float2 q = p - circle.xy;
                float2 x = float2(cos(middle), sin(middle));
                float2 y = float2(sin(middle), -cos(middle));
                float2 local = float2(abs(dot(q, x)), dot(q, y));
                float2 c = float2(sin(more.z * 0.5), cos(more.z * 0.5));
                float l = ALONG(length(local) - circle.z, q);
                float2 side = local - c * clamp(dot(local, c), 0, circle.z);
                float m = ALONG(length(side), side.x * (dot(q, x) < 0 ? -x : x) + side.y * y);
                return max(l, m * sign(c.y * local.x - c.x * local.y));
            }
            #ifdef STATED
            // The state's clips at the pixel: the rectangle's coverage (a pixel of a rectangle on whole pixels is in or out), and each
            // rounded clip's, its distance taken in its own space and turned into physical pixels. Takes the transform the commands'
            // distances are in.
            float BeginState(StatedOut input)
            {
                uint row = input.state * StateRows;
                float4 move = States.Load(row + 1);
                float4 rect = States.Load(row + 2);
                float2 physical = input.position.xy + TargetOrigin;
                float2 outside = max(rect.xy - physical, physical - rect.zw);
                float clip = saturate(0.5 - max(outside.x, outside.y));
                int count = int(move.w);
                for (int i = 0; i < count; i++)
                {
                    uint at = row + 3 + 4 * i;
                    float4 inverse = States.Load(at);
                    float4 more = States.Load(at + 1);
                    float2 q = float2(dot(physical, inverse.xz) + more.x, dot(physical, inverse.yw) + more.y);
                    TakeNormals(inverse);
                    clip *= saturate(0.5 - RoundedRectDistance(q, States.Load(at + 2), States.Load(at + 3)) * sign(more.z));
                }
                TakeTransform(States.Load(row));
                return clip;
            }
            // A glyph's texel at the pixel, sampled between the four nearest texels (Flutter samples transformed glyphs so,
            // text_contents.cc lines 325 to 333): the pixel's place in the glyph's quad, in the text's pixels, from the glyph's
            // origin in its page. A texel outside the glyph's box reads 0, as the padding around it in the page does.
            float2 TexelAt(StatedOut input) { return (input.local - input.rect.xy) * input.texelScale - 0.5; }
            bool InGlyph(StatedOut input, int2 texel) { return all(texel >= 0) && all(float2(texel) < input.rect.zw * input.texelScale); }
            float GrayTexel(StatedOut input, int2 texel)
            {
                return InGlyph(input, texel) ? Atlas.Load(int4(texel + input.atlas.xy, input.atlas.z, 0)) : 0;
            }
            float3 RgbTexel(StatedOut input, int2 texel)
            {
                return InGlyph(input, texel) ? AtlasRgb.Load(int4(texel + input.atlas.xy, input.atlas.z, 0)).rgb : 0;
            }
            float4 ColorTexel(StatedOut input, int2 texel)
            {
                return InGlyph(input, texel) ? AtlasColor.Load(int4(texel + input.atlas.xy, input.atlas.z, 0)) : 0;
            }
            float GrayAt(StatedOut input)
            {
                float2 t = TexelAt(input);
                int2 i = int2(floor(t));
                float2 f = t - floor(t);
                float top = lerp(GrayTexel(input, i), GrayTexel(input, i + int2(1, 0)), f.x);
                float bottom = lerp(GrayTexel(input, i + int2(0, 1)), GrayTexel(input, i + int2(1, 1)), f.x);
                return lerp(top, bottom, f.y);
            }
            float3 RgbAt(StatedOut input)
            {
                float2 t = TexelAt(input);
                int2 i = int2(floor(t));
                float2 f = t - floor(t);
                float3 top = lerp(RgbTexel(input, i), RgbTexel(input, i + int2(1, 0)), f.x);
                float3 bottom = lerp(RgbTexel(input, i + int2(0, 1)), RgbTexel(input, i + int2(1, 1)), f.x);
                return lerp(top, bottom, f.y);
            }
            float4 ColorAt(StatedOut input)
            {
                float2 t = TexelAt(input);
                int2 i = int2(floor(t));
                float2 f = t - floor(t);
                float4 top = lerp(ColorTexel(input, i), ColorTexel(input, i + int2(1, 0)), f.x);
                float4 bottom = lerp(ColorTexel(input, i + int2(0, 1)), ColorTexel(input, i + int2(1, 1)), f.x);
                return lerp(top, bottom, f.y);
            }
            #endif
            // A line, an ellipse, an arc, or a sector (row R4b): six rows from the instance's shape row, as D3D11Renderer.WriteCurve
            // writes them. A pixel shader of its own, so that the shapes' and the glyphs' shader does not grow with it: inside PS,
            // it made the GPU time of the frames scene 3 to 4 µs longer and that of the shapes scene 3 %. A line thinner than a pixel
            // covers the share of the pixel it lies on (the second term takes off what is past its far side).
            float4 PSCurve(VS_OUT input) : SV_Target
            {
                STATE_BEGIN(input)
                float2 p = AT(input);
                uint row = input.shape;
                float4 straight = input.color;
                float4 kind = Shapes.Load(row + 3);
                float4 geometry = Shapes.Load(row);
                float4 stroke = Shapes.Load(row + 1);
                float4 more = Shapes.Load(row + 2);
                float4 box = Shapes.Load(row + 4);
                float d;
                float2 across;
                if (kind.x < 4.5)
                {
                    float2 ends = geometry.zw - geometry.xy;
                    across = more.w > 0 ? float2(-ends.y, ends.x) : float2(0, 1);
                    d = LineDistance(p, geometry, stroke, more);
                }
                else if (kind.x < 6.5)
                {
                    float e = EllipseDistance(p - geometry.xy, geometry.zw, across);
                    d = kind.x < 5.5 ? e : abs(e) - ALONG(stroke.x, across);
                }
                else if (kind.x < 7.5)
                {
                    across = p - geometry.xy;
                    d = ArcDistance(p, geometry, stroke, more);
                }
                else
                {
                    across = 0;
                    d = SectorDistance(p, geometry, more);
                }
                float thick = ALONG(kind.z > 0 ? kind.z : 1e9, across);
            #ifdef STATED
                // The round end of a line can be deeper on the screen than half the line's width there.
                d = max(d, -0.5 * thick);
            #endif
                float alpha = saturate(0.5 - d) - saturate(0.5 - d - thick);
                float4 color = kind.y >= 0 ? GradientColor(int(kind.y), p, box) FADE(straight.a) : Premultiply(straight);
                return color * alpha CLIPPED;
            }
            // A rounded rectangle, its border, or a shadow (row R4): six rows from `row`, as D3D11Renderer.WriteShape writes them.
            float4 ShapeColor(float2 p, uint row, float4 straight)
            {
                float4 radii = Shapes.Load(row);
                float4 second = Shapes.Load(row + 1);
                float4 borderColor = Shapes.Load(row + 2);
                float4 kind = Shapes.Load(row + 3);
                float4 rect = Shapes.Load(row + 4);
                float4 elementRadii = Shapes.Load(row + 5);
                if (kind.x < 1.5)
                {
                    float outer = Coverage(p, rect, radii);
                    float4 fill = kind.y >= 0 ? GradientColor(int(kind.y), p, rect) : Premultiply(straight);
                    float4 widths = second;
                    if (any(widths > 0))
                    {
                        float4 inner = float4(rect.xy + widths.xy, rect.zw - widths.xy - widths.zw);
                        float4 innerRadii = max(0, radii - float4(max(widths.x, widths.y), max(widths.z, widths.y), max(widths.z, widths.w), max(widths.x, widths.w)));
                        float inside = inner.z > 0 && inner.w > 0 ? Coverage(p, inner, innerRadii) : 0;
                        float4 border = kind.z >= 0 ? GradientColor(int(kind.z), p, rect) : Premultiply(borderColor);
                        // The border lies over the fill, which covers the whole box, as CSS, Flutter, Avalonia, and GPUI draw it
                        // (GPUI's over, shaders.hlsl lines 840 to 844): a translucent border shows the fill under it.
                        fill = lerp(border + fill * (1 - border.a), fill, inside);
                    }
                    // A group's opacity given to its children multiplies the shape as a whole, its border over its fill (row R4c).
                    return fill * outer FADE(elementRadii.x);
                }
                float alpha = BlurredRect(p, rect, radii, kind.w);
                float element = Coverage(p, second, elementRadii);
                alpha = kind.x < 2.5 ? alpha * (1 - element) : (1 - alpha) * element;
                return Premultiply(straight) * alpha;
            }
            float4 PS(VS_OUT input) : SV_Target
            {
                STATE_BEGIN(input)
                if (input.shape != 0xFFFFFFFF)
                {
                    return ShapeColor(AT(input), input.shape, input.color) CLIPPED;
                }

                float alpha = input.color.a;
                if (input.atlas.w != 0)
                {
                    return COLOR_AT(input) * alpha CLIPPED;
                }

                if (input.atlas.z >= 0)
                {
                    float coverage = GRAY_AT(input);
                    float brightness = dot(input.color.rgb, float3(0.30, 0.59, 0.11));
                    float k = GrayscaleContrast * saturate(4.0 * (0.75 - brightness));
                    float contrasted = coverage * (k + 1.0) / (coverage * k + 1.0);
                    float4 g = GammaRatios;
                    alpha *= saturate(contrasted + contrasted * (1.0 - contrasted) * ((g.x * brightness + g.y) * contrasted + (g.z * brightness + g.w)));
                }
            #ifdef STATED
                else
                {
                    // A rectangle's edges, which a transform can turn off the pixels, are antialiased as a shape's.
                    alpha *= Coverage(input.local, input.rect, 0);
                }
                alpha *= clip;
            #endif
                return float4(input.color.rgb * alpha, alpha);
            }
            ClearTypeOut PSClearType(VS_OUT input)
            {
                STATE_BEGIN(input)
                float3 coverage = RGB_AT(input);
                coverage = IsBgr > 0.5 ? coverage.bgr : coverage;
                float3 color = input.color.rgb;
                float k = ClearTypeContrast * saturate(4.0 * (0.75 - dot(color, float3(0.30, 0.59, 0.11))));
                float3 contrasted = coverage * (k + 1.0) / (coverage * k + 1.0);
                float4 g = GammaRatios;
                float3 corrected = saturate(contrasted + contrasted * (1.0 - contrasted) * ((g.x * color + g.y) * contrasted + (g.z * color + g.w)));
                ClearTypeOut output;
                output.foreground = float4(color, 1.0);
                output.alpha = float4(input.color.a * corrected CLIPPED, 1.0);
                return output;
            }
            // The premultiplied color of brushed text at the pixel (row R4): the gradient of the run's rows over the run's box.
            float4 TextPaint(VS_OUT input)
            {
                float4 kind = Shapes.Load(input.shape + 3);
                return GradientColor(int(kind.y), AT(input), Shapes.Load(input.shape + 4)) FADE(input.color.a);
            }
            float3 Straight(float4 paint) { return paint.a > 0 ? paint.rgb / paint.a : float3(0, 0, 0); }
            // Grayscale and color glyphs with a gradient: PS's text, with the gradient's color at the pixel for the text's color.
            float4 PSText(VS_OUT input) : SV_Target
            {
                STATE_BEGIN(input)
                float4 paint = TextPaint(input);
                if (input.atlas.w != 0)
                {
                    return COLOR_AT(input) * paint.a CLIPPED;
                }

                float coverage = GRAY_AT(input);
                float brightness = dot(Straight(paint), float3(0.30, 0.59, 0.11));
                float k = GrayscaleContrast * saturate(4.0 * (0.75 - brightness));
                float contrasted = coverage * (k + 1.0) / (coverage * k + 1.0);
                float4 g = GammaRatios;
                return paint * saturate(contrasted + contrasted * (1.0 - contrasted) * ((g.x * brightness + g.y) * contrasted + (g.z * brightness + g.w))) CLIPPED;
            }
            // ClearType glyphs with a gradient: PSClearType, each channel corrected with the gradient's color at the pixel.
            ClearTypeOut PSClearTypeText(VS_OUT input)
            {
                STATE_BEGIN(input)
                float4 paint = TextPaint(input);
                float3 coverage = RGB_AT(input);
                coverage = IsBgr > 0.5 ? coverage.bgr : coverage;
                float3 color = Straight(paint);
                float k = ClearTypeContrast * saturate(4.0 * (0.75 - dot(color, float3(0.30, 0.59, 0.11))));
                float3 contrasted = coverage * (k + 1.0) / (coverage * k + 1.0);
                float4 g = GammaRatios;
                float3 corrected = saturate(contrasted + contrasted * (1.0 - contrasted) * ((g.x * color + g.y) * contrasted + (g.z * color + g.w)));
                ClearTypeOut output;
                output.foreground = float4(color, 1.0);
                output.alpha = float4(paint.a * corrected CLIPPED, 1.0);
                return output;
            }
            // A layer composited into its parent (row R4c): the layer's premultiplied pixels times the group's alpha. The quad is the
            // layer's bounds in its parent's pixels, and its atlas origin is 0, so the texel is the pixel less the bounds' corner.
            float4 PSLayer(VS_OUT input) : SV_Target
            {
                STATE_BEGIN(input)
                return Layer.Load(int3(LAYER_TEXEL(input), 0)) * input.color.a CLIPPED;
            }
            // An image (row IM1): its texture over the rectangle in the first of its shape rows, the corners of the part drawn (0 to 1)
            // in the second, sampled between the texels and the two nearest mipmaps. The texels are premultiplied; the instance's alpha
            // is a group's opacity. In a state, the rectangle's edges are antialiased as a solid rectangle's.
            float4 PSImage(VS_OUT input) : SV_Target
            {
                STATE_BEGIN(input)
                float4 rect = Shapes.Load(input.shape);
                float4 part = Shapes.Load(input.shape + 1);
                float2 at = (AT(input) - rect.xy) / rect.zw;
                float alpha = input.color.a;
            #ifdef STATED
                alpha *= Coverage(input.local, input.rect, 0);
            #endif
                return Image.Sample(Trilinear, lerp(part.xy, part.zw, at)) * alpha CLIPPED;
            }
            // A path (row R5): one quad for each of its cells of 16 by 16 units, or for a run of cells it covers whole. Three rows from the
            // instance's shape row, as D3D11Renderer.WritePath writes them: the origin of the grid, the size of a unit, and the fill rule
            // plus 2 for a fill without smooth edges; the gradient's row; the gradient's box. The instance has the cell's column, its row, the number of columns, and the turns around
            // the corner its sums start from; the first of its edges, and their number.
            struct PathVertexOut
            {
                float4 position : SV_Position; nointerpolation float4 color : COLOR; float2 local : LOCAL; nointerpolation int4 cell : CELL;
                nointerpolation uint shape : SHAPE; nointerpolation uint state : STATE;
            };
            // The corners are computed from whole numbers of cells, so that cells side by side share their corners to the bit and no pixel
            // on their common side is drawn twice or left out. The cells reach a unit past the path, so the quads are not grown.
            #ifdef STATED
            PathVertexOut VSPath(VertexIn input, uint state : STATE, float texelScale : TEXELSCALE)
            #else
            PathVertexOut VSPath(VertexIn input)
            #endif
            {
                float4 place = Shapes.Load(input.shape);
                float2 corner = float2(input.vertexId & 1, input.vertexId >> 1);
                float2 cell = input.rect.xy + corner * float2(input.rect.z, 1);
                PathVertexOut output;
                output.local = place.xy + cell * 16 * place.z;
            #ifdef STATED
                float4 axes = States.Load(state * StateRows);
                float4 move = States.Load(state * StateRows + 1);
                float2 target = float2(dot(output.local, axes.xz) + move.x, dot(output.local, axes.yw) + move.y) - TargetOrigin;
                output.state = state;
            #else
                float2 target = output.local;
                output.state = 0;
            #endif
                output.position = float4(target.x * InverseSize.x * 2 - 1, 1 - target.y * InverseSize.y * 2, 0, 1);
                uint c = input.color;
                output.color = float4(c & 0xFF, (c >> 8) & 0xFF, (c >> 16) & 0xFF, c >> 24) / 255.0;
                output.cell = int4(int(input.rect.x), int(input.atlasOrigin), int(input.page), int(input.rect.w));
                output.shape = input.shape;
                return output;
            }
            #ifdef PATH
            // The integral of clamp(v, 0, 1) from 0 to u.
            float PathStep(float u) { return u <= 0 ? 0 : (u < 1 ? u * u * 0.5 : u - 0.5); }
            // One point in each of 32 rows and columns of a pixel: the rows in order, the columns in the order of reversed bits.
            static const float4 PathColumns[8] =
            {
                float4(0, 8, 4, 12), float4(2, 10, 6, 14), float4(1, 9, 5, 13), float4(3, 11, 7, 15),
                float4(0.5, 8.5, 4.5, 12.5), float4(2.5, 10.5, 6.5, 14.5), float4(1.5, 9.5, 5.5, 13.5), float4(3.5, 11.5, 7.5, 15.5),
            };
            // An edge of the cell in the pixel's coordinates, and whether it starts or ends on the left side the cell's turns are counted
            // from: PathCells cuts edges exactly there.
            void PathEdge(uint at, float2 corner, float2 unit, float left, out float2 a, out float2 b, out bool enters, out bool leaves)
            {
                float4 edge = Edges.Load(int(at));
                enters = edge.x == left && edge.z > left;
                leaves = edge.z == left && edge.x > left;
                a = (edge.xy - corner) / unit;
                b = (edge.zw - corner) / unit;
            }
            // What an edge adds to the turns around four points: the way to a point goes down the cell's left side and then right.
            int4 PathTurns(float2 a, float2 b, float slope, bool enters, bool leaves, float4 x, float4 y)
            {
                int4 crossed = ((a.y <= y) != (b.y <= y)) && (a.x + (y - a.y) * slope < x);
                int4 turns = (b.y > a.y ? 1 : -1) * crossed;
                if (enters) { turns -= int4(y >= a.y); }
                if (leaves) { turns += int4(y >= b.y); }
                return turns;
            }
            // How many of the pixel's 32 rows of points are above a height.
            uint PathRows(float y) { return uint(clamp(ceil(y * 32 - 0.5), 0, 32)); }
            uint PathMask(uint rows) { return rows >= 32 ? 0xFFFFFFFF : (1u << rows) - 1; }
            // The share of a pixel inside the path, from the edges of its cell. The mean of the turns around the points of the pixel is a sum
            // of areas, exact for straight edges, and is the share while the turns stay in 0 and 1, or in 0 and -1. That is so when no row
            // of the pixel crosses two edges and the turns around its corners are such; other pixels count 32 points, and use the count
            // when the turns around these are not (design, "How a path is drawn").
            float PathCoverage(float2 corner, float2 unit, float left, uint start, uint count, int turns, bool evenOdd, bool aliased)
            {
                float sum = turns;
                int4 corners = turns;
                int middle = turns;
                uint once = 0;
                uint twice = 0;
                float2 a;
                float2 b;
                bool enters;
                bool leaves;
                uint n;
                [loop]
                for (n = 0; n < count; n++)
                {
                    PathEdge(start + n, corner, unit, left, a, b, enters, leaves);
                    float slope = a.y != b.y ? (b.x - a.x) / (b.y - a.y) : 0;
                    middle += PathTurns(a, b, slope, enters, leaves, 0.5, 0.5).x;
                    if (enters) { sum -= saturate(1 - a.y); }
                    if (leaves) { sum += saturate(1 - b.y); }
                    float y0 = saturate(a.y);
                    float y1 = saturate(b.y);
                    if (y0 != y1)
                    {
                        float x0 = a.x + (y0 - a.y) * slope;
                        float x1 = a.x + (y1 - a.y) * slope;
                        float low = min(x0, x1);
                        float high = max(x0, x1);
                        float share = high - low > 0.001 ? (PathStep(1 - low) - PathStep(1 - high)) / (high - low) : saturate(1 - (low + high) * 0.5);
                        sum += (y1 - y0) * share;
                        if (high > 0 && low < 1)
                        {
                            uint rows = PathMask(PathRows(max(a.y, b.y))) & ~PathMask(PathRows(min(a.y, b.y)));
                            twice |= once & rows;
                            once |= rows;
                        }
                    }
                    corners += PathTurns(a, b, slope, enters, leaves, float4(0, 1, 0, 1), float4(0, 0, 1, 1));
                }
                if (aliased) { return (evenOdd ? (middle & 1) : middle) != 0 ? 1 : 0; }
                int least = min(min(corners.x, corners.y), min(corners.z, corners.w));
                int most = max(max(corners.x, corners.y), max(corners.z, corners.w));
                float share = min(abs(sum), 1);
                [branch]
                if (twice != 0 || least < -1 || most > 1 || most - least > 1)
                {
                    int4 around[8];
                    uint k;
                    [unroll] for (k = 0; k < 8; k++) { around[k] = turns; }
                    [loop]
                    for (n = 0; n < count; n++)
                    {
                        PathEdge(start + n, corner, unit, left, a, b, enters, leaves);
                        float slope = a.y != b.y ? (b.x - a.x) / (b.y - a.y) : 0;
                        [branch]
                        if (enters || leaves || (min(a.y, b.y) < 1 && max(a.y, b.y) > 0))
                        {
                            [unroll]
                            for (k = 0; k < 8; k++)
                            {
                                around[k] += PathTurns(
                                    a, b, slope, enters, leaves, (PathColumns[k] + 0.25) / 16, (float4(0, 1, 2, 3) + 4 * k + 0.5) / 32);
                            }
                        }
                    }
                    int4 lowest = 0;
                    int4 highest = 0;
                    float inside = 0;
                    [unroll]
                    for (k = 0; k < 8; k++)
                    {
                        lowest = min(lowest, around[k]);
                        highest = max(highest, around[k]);
                        inside += dot(float4(evenOdd ? (around[k] & 1) != 0 : around[k] != 0), 1);
                    }
                    least = min(min(lowest.x, lowest.y), min(lowest.z, lowest.w));
                    most = max(max(highest.x, highest.y), max(highest.z, highest.w));
                    if (most - least > 1) { share = inside / 32; }
                }
                return share;
            }
            float4 PSPath(PathVertexOut input) : SV_Target
            {
            #ifdef STATED
                StatedOut stated = (StatedOut)0;
                stated.position = input.position;
                stated.state = input.state;
                float clip = BeginState(stated);
                float2 p = input.local;
            #else
                float2 p = input.position.xy;
            #endif
                float4 place = Shapes.Load(input.shape);
                float gradient = Shapes.Load(input.shape + 1).x;
                float coverage = 1;
                [branch]
                if (input.cell.z > 0)
                {
                    // The size of a pixel in the cell's units, along each of the path's sides: a transform may scale them apart. The cells'
                    // margin holds 1.5 (PathRecord.Span).
                #ifdef STATED
                    float4 axes = States.Load(input.state * StateRows);
                    float2 unit = min(1 / (float2(length(axes.xy), length(axes.zw)) * place.z), 1.5);
                #else
                    float2 unit = 1 / place.z;
                #endif
                    float2 corner = (p - place.xy) / place.z - 0.5 * unit;
                    coverage = PathCoverage(corner, unit, input.cell.x * 16 - 1, uint(input.cell.y), uint(input.cell.z), input.cell.w, (int(place.w) & 1) != 0,
                        place.w >= 2);
                }
                float4 color = gradient >= 0 ? GradientColor(int(gradient), p, Shapes.Load(input.shape + 2)) * input.color.a : Premultiply(input.color);
                return color * coverage CLIPPED;
            }
            #endif
            #ifdef STATED
            // The quad of a command in a state: its corners, grown by a physical pixel for the antialiasing of edges the transform
            // turns, through the state's transform. A layer's composite (texelScale 0) is in physical pixels already.
            StatedOut VSStated(VertexIn input, uint state : STATE, float texelScale : TEXELSCALE)
            {
                uint row = state * StateRows;
                float4 axes = States.Load(row);
                float4 move = States.Load(row + 1);
                bool physicalQuad = texelScale == 0;
                // A transform that flattens the plane (move.z 0) is not grown: its quads have no area. Neither is a rectangle with no
                // width or no height: grown, its antialiasing drew a line half covered where nothing is, and its gradient's and its
                // image's place in it would be divided by 0 (Issue #1189).
                float2 grow = 0;
                if (!physicalQuad && move.z > 0 && min(input.rect.z, input.rect.w) > 0)
                {
                    TakeTransform(axes);
                    grow = 1 / AxisSpans;
                }
                float2 corner = float2(input.vertexId & 1, input.vertexId >> 1);
                float2 local = input.rect.xy - grow + corner * (input.rect.zw + 2 * grow);
                float2 pixel = physicalQuad ? local : float2(dot(local, axes.xz) + move.x, dot(local, axes.yw) + move.y);
                StatedOut output;
                float2 target = pixel - TargetOrigin;
                output.position = float4(target.x * InverseSize.x * 2 - 1, 1 - target.y * InverseSize.y * 2, 0, 1);
                uint c = input.color;
                output.color = float4(c & 0xFF, (c >> 8) & 0xFF, (c >> 16) & 0xFF, c >> 24) / 255.0;
                bool solid = input.page == 0xFFFFFFFF;
                bool color = !solid && (input.page & 0x40000000) != 0;
                output.atlas = int4(input.atlasOrigin & 0xFFFF, input.atlasOrigin >> 16, solid ? -1 : int(input.page & 0x3FFFFFFF), color ? 1 : 0);
                output.shape = input.shape;
                output.local = local;
                output.rect = input.rect;
                output.state = state;
                output.texelScale = texelScale;
                return output;
            }
            #endif
            """u8;

    /// <summary>
    /// Gets the vertex shader's entry point, NUL-terminated.
    /// </summary>
    public static ReadOnlySpan<byte> VertexEntry => "VS\0"u8;

    /// <summary>
    /// Gets the pixel shader's entry point, NUL-terminated.
    /// </summary>
    public static ReadOnlySpan<byte> PixelEntry => "PS\0"u8;

    /// <summary>
    /// Gets the ClearType pixel shader's entry point, NUL-terminated.
    /// </summary>
    public static ReadOnlySpan<byte> ClearTypePixelEntry => "PSClearType\0"u8;

    /// <summary>
    /// Gets the entry point of the pixel shader of lines, ellipses, arcs, and sectors, NUL-terminated.
    /// </summary>
    public static ReadOnlySpan<byte> CurvePixelEntry => "PSCurve\0"u8;

    /// <summary>
    /// Gets the entry point of the pixel shader of grayscale and color glyphs with a gradient, NUL-terminated.
    /// </summary>
    public static ReadOnlySpan<byte> TextPixelEntry => "PSText\0"u8;

    /// <summary>
    /// Gets the entry point of the pixel shader of ClearType glyphs with a gradient, NUL-terminated.
    /// </summary>
    public static ReadOnlySpan<byte> ClearTypeTextPixelEntry => "PSClearTypeText\0"u8;

    /// <summary>
    /// Gets the entry point of the pixel shader that composites a layer into its parent, NUL-terminated.
    /// </summary>
    public static ReadOnlySpan<byte> LayerPixelEntry => "PSLayer\0"u8;

    /// <summary>
    /// Gets the entry point of the pixel shader of images (row IM1), NUL-terminated.
    /// </summary>
    public static ReadOnlySpan<byte> ImagePixelEntry => "PSImage\0"u8;

    /// <summary>
    /// Gets the entry point of the vertex shader of paths (row R5), NUL-terminated; compiled with <c>STATED</c>, it is that of paths inside
    /// a clip or a transform.
    /// </summary>
    public static ReadOnlySpan<byte> PathVertexEntry => "VSPath\0"u8;

    /// <summary>
    /// Gets the entry point of the pixel shader of paths, NUL-terminated; it is in the source compiled with <c>PATH</c>.
    /// </summary>
    public static ReadOnlySpan<byte> PathPixelEntry => "PSPath\0"u8;

    /// <summary>
    /// Gets the entry point of the vertex shader of the commands inside a clip or a transform (row R4d), NUL-terminated; it is in
    /// the source compiled with <c>STATED</c>.
    /// </summary>
    public static ReadOnlySpan<byte> StatedVertexEntry => "VSStated\0"u8;

    /// <summary>
    /// Gets the vertex shader model, NUL-terminated (feature level 10.0 and up).
    /// </summary>
    public static ReadOnlySpan<byte> VertexTarget => "vs_4_0\0"u8;

    /// <summary>
    /// Gets the pixel shader model, NUL-terminated.
    /// </summary>
    public static ReadOnlySpan<byte> PixelTarget => "ps_4_0\0"u8;
}
