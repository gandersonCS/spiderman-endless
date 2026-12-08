using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace SpiderManEndless.Views;

/// <summary>
/// The campaign's comic book, in 3D on Peter's desk: closed (the user's book model, with the comic
/// cover on the front), or open (the open book model, with the chapter's pages drawn on it). It
/// can hop when the chapter changes, open and close (the cover swings over), and turn its pages.
/// <see cref="UI.CampaignLayer"/> decides what it does; this just draws it.
/// </summary>
/// <remarks>
/// <para>
/// World space: Y is up, the desk is the plane y = 0, and the camera looks down at it from the
/// +Z side (so far away is -Z, the top of the screen).
/// </para>
/// <para>
/// The closed model (Models/closed_book.obj) has its front cover on the face that points down, so
/// it's turned over (half a turn about X), which also puts the cover the right way up from here.
/// The open model (Models/open_book.obj, exported from the "open books" .blend) has its pages on
/// top; their faces get new texture coordinates that spread the page picture (a render target the
/// layer draws the comic pages into) flat across both pages.
/// </para>
/// </remarks>
public sealed class CampaignBook : IDisposable
{
    // ---- sizes (world units) ----

    /// <summary>The closed model is shrunk to this (its pages are about as big as the open book's)</summary>
    private const float ClosedScale = 0.4f;
    private const float ClosedThickness = 0.55f;      // and flattened a bit: a comic, not a dictionary

    /// <summary>The open model is scaled up to this (taller than wide, so each page is comic-shaped)</summary>
    private static readonly Vector3 OpenScale = new(2f, 2f, 2.6f);

    // where the open model's pages are (its own units): see the class remarks
    private const float GutterX = -0.02f;
    private const float LeftPageX = -0.655f, RightPageX = 0.625f;
    private const float PageZ = 0.35f;
    private const float LeafLift = 0.012f;

    private readonly GraphicsDevice _device;
    private readonly BasicEffect _effect;
    private readonly Texture2D _closedTexture;
    private readonly Texture2D _openTexture;
    private readonly Texture2D _deskTexture;
    private readonly Texture2D _shadow;
    private readonly VertexPositionNormalTexture[] _closed;
    private readonly VertexPositionNormalTexture[] _openLeft;        // the left half's cover, edges and spine
    private readonly VertexPositionNormalTexture[] _openRight;       // ...and the right half's
    private readonly VertexPositionNormalTexture[] _leftPage;        // the left page's top (page picture)
    private readonly VertexPositionNormalTexture[] _rightPage;       // ...and the right's
    private readonly VertexPositionNormalTexture[] _desk;
    private readonly Vector3 _closedCenter;
    private readonly float _closedHalfHeight;
    private readonly VertexPositionNormalTexture[] _leafFront = new VertexPositionNormalTexture[LeafSegments * 6];
    private readonly VertexPositionNormalTexture[] _leafBack = new VertexPositionNormalTexture[LeafSegments * 6];
    private const int LeafSegments = 10;

    private static readonly RasterizerState NoCull = new() { CullMode = CullMode.None };

    /// <param name="device">The graphics device</param>
    /// <param name="closed">Models/closed_book.obj</param>
    /// <param name="open">Models/open_book.obj</param>
    /// <param name="closedTexture">Textures/Menu/book_closed (the comic cover on the front)</param>
    /// <param name="openTexture">Textures/Menu/book_open (the red book's covers and edges)</param>
    /// <param name="deskTexture">Textures/Menu/desk_wood (tiles across the desk)</param>
    public CampaignBook(GraphicsDevice device, ObjModel closed, ObjModel open, Texture2D closedTexture, Texture2D openTexture,
        Texture2D deskTexture)
    {
        _device = device;
        _closedTexture = closedTexture;
        _openTexture = openTexture;
        _deskTexture = deskTexture;
        _effect = new BasicEffect(device) { TextureEnabled = true, LightingEnabled = true, PreferPerPixelLighting = true };
        _shadow = MakeShadow(device);

        _closed = ObjModel.ToVertices(closed.Triangles);
        var b = closed.Bounds;
        _closedCenter = (b.Min + b.Max) / 2;
        _closedHalfHeight = (b.Max.Y - b.Min.Y) / 2 * ClosedScale * ClosedThickness;

        // the open book: page tops get the page picture, the rest keeps the red book's own texture
        // (the .blend's atlas has 16 books; book_open.png is just the first, red one's quarter)
        var pageTops = new List<ObjModel.Triangle>();
        var rest = new List<ObjModel.Triangle>();
        foreach (var t in open.Triangles)
            (IsPageTop(t) ? pageTops : rest).Add(t);
        _openLeft = ObjModel.ToVertices(rest.Where(t => t.Center.X < GutterX), ToRedBook);
        _openRight = ObjModel.ToVertices(rest.Where(t => t.Center.X >= GutterX), ToRedBook);
        _leftPage = ObjModel.ToVertices(pageTops.Where(t => t.Center.X < GutterX), PagePicture);
        _rightPage = ObjModel.ToVertices(pageTops.Where(t => t.Center.X >= GutterX), PagePicture);

        _desk = MakeDesk();
    }

    /// <summary>
    /// The page faces: their texture coordinates sit in the atlas's strip of page edges (a quarter
    /// of the way across, in the first book's quarter), and they face up
    /// </summary>
    private static bool IsPageTop(ObjModel.Triangle t)
    {
        var uv = (t.A.TextureCoordinate + t.B.TextureCoordinate + t.C.TextureCoordinate) / 3;
        // back to the first book's quarter of the atlas, the .obj's way up (0 at the bottom)
        float u = uv.X * 4, v = (1 - uv.Y - 0.75f) * 4;
        return u > 0.78f && u < 0.93f && v > 0.15f && v < 0.4f && t.Normal.Y > 0.45f;
    }

    /// <summary>The first book's quarter of the atlas, stretched over the whole of book_open.png</summary>
    private static VertexPositionNormalTexture ToRedBook(VertexPositionNormalTexture v)
        => v with { TextureCoordinate = new Vector2(v.TextureCoordinate.X * 4, v.TextureCoordinate.Y * 4) };

    /// <summary>The page picture laid flat across the pages: left page = left half, right page = right half</summary>
    private static VertexPositionNormalTexture PagePicture(VertexPositionNormalTexture v)
        => v with { TextureCoordinate = PageUv(v.Position.X, v.Position.Z) };

    private static Vector2 PageUv(float x, float z)
    {
        float u = x < GutterX
            ? 0.5f * (x - LeftPageX) / (GutterX - LeftPageX)
            : 0.5f + 0.5f * (x - GutterX) / (RightPageX - GutterX);
        return new Vector2(Math.Clamp(u, 0f, 1f), Math.Clamp((z + PageZ) / (2 * PageZ), 0f, 1f));
    }

    /// <summary>The page picture's shape (width / height): draw the pages to a render target this shape</summary>
    public static float PageAspect => (RightPageX - LeftPageX) * OpenScale.X / (2 * PageZ * OpenScale.Z);

    // ---------------------------------------------------------------- the scene

    /// <summary>The camera: where it is and what it looks at</summary>
    public Vector3 CameraPosition { get; set; } = new(0, 5f, 3.2f);
    public Vector3 CameraTarget { get; set; } = new(0, 0, 0.2f);
    public float FieldOfView { get; set; } = MathHelper.ToRadians(36);

    /// <summary>The desk's lamp: brightness (1 = normal) and its warm color</summary>
    public float Light { get; set; } = 1f;

    private Matrix View => Matrix.CreateLookAt(CameraPosition, CameraTarget, Vector3.Up);

    private Matrix Projection(Viewport viewport)
        => Matrix.CreatePerspectiveFieldOfView(FieldOfView, viewport.AspectRatio, 0.1f, 60f);

    /// <summary>Where a point in the world shows up on the screen (pixels of the viewport)</summary>
    public Vector2 ToScreen(Vector3 world, Viewport viewport)
    {
        var p = viewport.Project(world, Projection(viewport), View, Matrix.Identity);
        return new Vector2(p.X - viewport.X, p.Y - viewport.Y);
    }

    /// <summary>
    /// The closed book's corners on screen (for clicking it), when it's lying at <paramref name="at"/>
    /// </summary>
    public Rectangle ClosedBookOnScreen(Vector3 at, Viewport viewport)
    {
        float hx = 3.29f / 2 * ClosedScale, hz = 4.64f / 2 * ClosedScale;
        var corners = new[]
        {
            at + new Vector3(-hx, 0, -hz), at + new Vector3(hx, 0, -hz),
            at + new Vector3(-hx, 0, hz), at + new Vector3(hx, 0, hz),
        };
        var points = corners.Select(c => ToScreen(c, viewport)).ToArray();
        float x0 = points.Min(p => p.X), x1 = points.Max(p => p.X), y0 = points.Min(p => p.Y), y1 = points.Max(p => p.Y);
        return new Rectangle((int)x0, (int)y0, (int)(x1 - x0), (int)(y1 - y0));
    }

    /// <summary>Starts a frame of 3D: depth on, the lamp set up</summary>
    public void Begin(Viewport viewport)
    {
        _device.Viewport = viewport;
        _device.DepthStencilState = DepthStencilState.Default;
        _device.BlendState = BlendState.Opaque;
        _device.RasterizerState = RasterizerState.CullNone;
        _device.SamplerStates[0] = SamplerState.LinearClamp;

        _effect.View = View;
        _effect.Projection = Projection(viewport);
        _effect.LightingEnabled = true;
        _effect.AmbientLightColor = new Vector3(0.42f, 0.36f, 0.30f) * Light;
        _effect.DirectionalLight0.Enabled = true;
        _effect.DirectionalLight0.Direction = Vector3.Normalize(new Vector3(0.45f, -1f, -0.35f));
        _effect.DirectionalLight0.DiffuseColor = new Vector3(0.78f, 0.70f, 0.58f) * Light;
        _effect.DirectionalLight0.SpecularColor = new Vector3(0.10f, 0.09f, 0.08f) * Light;
        _effect.DirectionalLight1.Enabled = true;
        _effect.DirectionalLight1.Direction = Vector3.Normalize(new Vector3(-0.6f, -0.4f, 0.5f));
        _effect.DirectionalLight1.DiffuseColor = new Vector3(0.10f, 0.14f, 0.24f) * Light;     // the monitor's blue glow
        _effect.DirectionalLight1.SpecularColor = Vector3.Zero;
        _effect.DirectionalLight2.Enabled = false;
        _effect.SpecularPower = 24;
        _effect.Alpha = 1;
        _effect.DiffuseColor = Vector3.One;
        _effect.EmissiveColor = Vector3.Zero;
    }

    /// <summary>The desk under everything</summary>
    public void DrawDesk()
    {
        _device.SamplerStates[0] = SamplerState.LinearWrap;
        Draw(_desk, _deskTexture, Matrix.Identity);
        _device.SamplerStates[0] = SamplerState.LinearClamp;
    }

    /// <summary>A soft shadow on the desk under something (a rectangle of this size, centered here)</summary>
    public void DrawShadow(Vector3 center, Vector2 size, float strength)
    {
        if (strength <= 0)
            return;
        float hx = size.X / 2, hz = size.Y / 2;
        float y = 0.002f;
        var n = Vector3.Up;
        var quad = new[]
        {
            new VertexPositionNormalTexture(center + new Vector3(-hx, y, -hz), n, new Vector2(0, 0)),
            new VertexPositionNormalTexture(center + new Vector3(hx, y, -hz), n, new Vector2(1, 0)),
            new VertexPositionNormalTexture(center + new Vector3(-hx, y, hz), n, new Vector2(0, 1)),
            new VertexPositionNormalTexture(center + new Vector3(hx, y, -hz), n, new Vector2(1, 0)),
            new VertexPositionNormalTexture(center + new Vector3(hx, y, hz), n, new Vector2(1, 1)),
            new VertexPositionNormalTexture(center + new Vector3(-hx, y, hz), n, new Vector2(0, 1)),
        };
        _device.BlendState = BlendState.AlphaBlend;
        _device.DepthStencilState = DepthStencilState.DepthRead;
        _effect.LightingEnabled = false;
        _effect.DiffuseColor = Vector3.One;
        _effect.Alpha = strength;
        _effect.World = Matrix.Identity;
        _effect.Texture = _shadow;
        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawUserPrimitives(PrimitiveType.TriangleList, quad, 0, 2);
        }
        _effect.Alpha = 1;
        _effect.LightingEnabled = true;
        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.Default;
    }

    /// <summary>How the closed book sits: lying at <paramref name="at"/> (its middle, on the desk), lifted and turned</summary>
    public Matrix ClosedWorld(Vector3 at, float lift = 0, float spin = 0, float tilt = 0)
        => Matrix.CreateTranslation(-_closedCenter)
           * Matrix.CreateScale(ClosedScale, ClosedScale * ClosedThickness, ClosedScale)
           * Matrix.CreateRotationX(MathF.PI)                     // cover side up (see the class remarks)
           * Matrix.CreateRotationZ(tilt)
           * Matrix.CreateRotationY(spin)
           * Matrix.CreateTranslation(at + new Vector3(0, _closedHalfHeight + lift, 0));

    /// <summary>The closed book (the comic cover on top)</summary>
    public void DrawClosed(Matrix world, float brightness = 1)
    {
        _effect.DiffuseColor = new Vector3(brightness);
        Draw(_closed, _closedTexture, world);
        _effect.DiffuseColor = Vector3.One;
    }

    /// <summary>How the open book sits: its middle (the spine) at <paramref name="at"/></summary>
    public static Matrix OpenWorld(Vector3 at)
        => Matrix.CreateScale(OpenScale) * Matrix.CreateTranslation(at + new Vector3(0, 0.08f * OpenScale.Y, 0));

    /// <summary>
    /// The open book. Each page has its own picture (the left half of <paramref name="left"/> on the
    /// left page, the right half of <paramref name="right"/> on the right): while a page turns, the
    /// two sides show different spreads. Leave a side null to leave that half of the book out
    /// (while the cover's swinging open, the left half isn't there yet)
    /// </summary>
    public void DrawOpen(Matrix world, Texture2D left, Texture2D right)
    {
        if (left != null)
        {
            Draw(_openLeft, _openTexture, world);
            DrawPage(_leftPage, left, world);
        }
        if (right != null)
        {
            Draw(_openRight, _openTexture, world);
            DrawPage(_rightPage, right, world);
        }
    }

    private void DrawPage(VertexPositionNormalTexture[] page, Texture2D picture, Matrix world)
    {
        // paper isn't shiny, and it's lit a little brighter than the covers so the pages read well
        var ambient = _effect.AmbientLightColor;
        _effect.AmbientLightColor = ambient * 1.35f;
        _effect.DirectionalLight0.SpecularColor = Vector3.Zero;
        Draw(page, picture, world);
        _effect.AmbientLightColor = ambient;
        _effect.DirectionalLight0.SpecularColor = new Vector3(0.10f, 0.09f, 0.08f) * Light;
    }

    /// <summary>
    /// A turning page (or the cover, swinging open): hinged at the spine, <paramref name="angle"/> 0
    /// lying over the right page, π lying over the left. Its upper side (lying on the right) shows the
    /// right half of <paramref name="front"/>, its other side the left half of <paramref name="back"/>.
    /// With <paramref name="frontWhole"/> the upper side shows all of <paramref name="front"/> (the cover art)
    /// </summary>
    /// <param name="forward">Which way it's going: forward (right to left, the next page) or back. The
    /// tip lags behind, curling the paper the other way</param>
    public void DrawLeaf(Matrix world, float angle, Texture2D front, Texture2D back, bool frontWhole = false, bool forward = true)
    {
        // the paper curls a little as it goes over: the tip lags behind the hinge
        float a = MathHelper.Clamp(angle, 0.1f, MathF.PI - 0.1f);
        float curl = 0.7f * MathF.Sin(a) * (forward ? -1 : 1);
        float width = RightPageX - GutterX;
        var hinge = new Vector3(GutterX, 0.035f, 0);
        var points = new Vector3[LeafSegments + 1];
        var p = hinge;
        points[0] = p;
        for (int i = 1; i <= LeafSegments; i++)
        {
            float t = (i - 0.5f) / LeafSegments;
            float segmentAngle = a + curl * t;
            p += new Vector3(MathF.Cos(segmentAngle), MathF.Sin(segmentAngle), 0) * (width / LeafSegments);
            points[i] = p + new Vector3(0, LeafLift, 0);
        }

        for (int i = 0; i < LeafSegments; i++)
        {
            float s0 = i / (float)LeafSegments, s1 = (i + 1) / (float)LeafSegments;
            var p0 = points[i];
            var p1 = points[i + 1];
            var normal = Vector3.Normalize(Vector3.Cross(p1 - p0, new Vector3(0, 0, -1)));

            // upper side: the right page's picture (u from the gutter out to the edge)
            float f0 = frontWhole ? s0 : 0.5f + 0.5f * s0, f1 = frontWhole ? s1 : 0.5f + 0.5f * s1;
            Quad(_leafFront, i * 6, p0, p1, normal, f0, f1);
            // other side: the left page's picture, mirrored (the tip ends up on the far left)
            float b0 = 0.5f - 0.5f * s0, b1 = 0.5f - 0.5f * s1;
            Quad(_leafBack, i * 6, p0 - normal * 0.002f, p1 - normal * 0.002f, -normal, b0, b1);
        }

        var ambient = _effect.AmbientLightColor;
        _effect.AmbientLightColor = ambient * 1.35f;
        _device.RasterizerState = NoCull;
        if (front != null)
            Draw(_leafFront, front, world);
        if (back != null)
            Draw(_leafBack, back, world);
        _effect.AmbientLightColor = ambient;
    }

    private static void Quad(VertexPositionNormalTexture[] into, int at, Vector3 p0, Vector3 p1, Vector3 normal, float u0, float u1)
    {
        var a = p0 + new Vector3(0, 0, -PageZ);
        var b = p1 + new Vector3(0, 0, -PageZ);
        var c = p0 + new Vector3(0, 0, PageZ);
        var d = p1 + new Vector3(0, 0, PageZ);
        into[at] = new VertexPositionNormalTexture(a, normal, new Vector2(u0, 0));
        into[at + 1] = new VertexPositionNormalTexture(b, normal, new Vector2(u1, 0));
        into[at + 2] = new VertexPositionNormalTexture(c, normal, new Vector2(u0, 1));
        into[at + 3] = new VertexPositionNormalTexture(b, normal, new Vector2(u1, 0));
        into[at + 4] = new VertexPositionNormalTexture(d, normal, new Vector2(u1, 1));
        into[at + 5] = new VertexPositionNormalTexture(c, normal, new Vector2(u0, 1));
    }

    private void Draw(VertexPositionNormalTexture[] vertices, Texture2D texture, Matrix world)
    {
        if (vertices.Length == 0)
            return;
        _effect.World = world;
        _effect.Texture = texture;
        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawUserPrimitives(PrimitiveType.TriangleList, vertices, 0, vertices.Length / 3);
        }
    }

    /// <summary>The desk: a big flat rectangle with the wood repeating across it</summary>
    private static VertexPositionNormalTexture[] MakeDesk()
    {
        const float hx = 9, hz = 6, tile = 1.6f;
        var n = Vector3.Up;
        VertexPositionNormalTexture V(float x, float z) => new(new Vector3(x, 0, z), n, new Vector2(x / tile, z / tile));
        return new[] { V(-hx, -hz), V(hx, -hz), V(-hx, hz), V(hx, -hz), V(hx, hz), V(-hx, hz) };
    }

    /// <summary>A soft dark blob that fades out to its edges (for shadows)</summary>
    private static Texture2D MakeShadow(GraphicsDevice device)
    {
        const int size = 64;
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                // a rounded rectangle, softened at the edges
                float dx = MathF.Max(0, MathF.Abs(x + 0.5f - size / 2f) - size * 0.2f) / (size * 0.3f);
                float dy = MathF.Max(0, MathF.Abs(y + 0.5f - size / 2f) - size * 0.2f) / (size * 0.3f);
                float d = MathF.Sqrt(dx * dx + dy * dy);
                float a = Math.Clamp(1 - d, 0, 1);
                a = a * a * 0.85f;
                pixels[y * size + x] = new Color(0, 0, 0) * a;       // premultiplied
            }
        }
        var texture = new Texture2D(device, size, size);
        texture.SetData(pixels);
        return texture;
    }

    public void Dispose()
    {
        _effect.Dispose();
        _shadow.Dispose();
    }
}
