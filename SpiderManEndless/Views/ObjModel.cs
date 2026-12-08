using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace SpiderManEndless.Views;

/// <summary>
/// A 3D model read from a Wavefront .obj file (positions, texture coordinates and normals; faces
/// with any number of corners are split into triangles). Just enough for the campaign book: the
/// .obj files are copied into Content/Models as they are (see the Content Builder) and read here.
/// </summary>
public sealed class ObjModel
{
    /// <summary>One triangle's three corners</summary>
    public readonly record struct Triangle(VertexPositionNormalTexture A, VertexPositionNormalTexture B, VertexPositionNormalTexture C)
    {
        /// <summary>The middle of the triangle</summary>
        public Vector3 Center => (A.Position + B.Position + C.Position) / 3;

        /// <summary>Which way the triangle faces (from its corners' normals)</summary>
        public Vector3 Normal => Vector3.Normalize(A.Normal + B.Normal + C.Normal);
    }

    /// <summary>Every triangle in the model, in file order</summary>
    public List<Triangle> Triangles { get; } = new();

    /// <summary>The smallest box around the model</summary>
    public BoundingBox Bounds { get; private set; }

    /// <summary>
    /// Reads a model. Texture coordinates are flipped to MonoGame's way up (0 at the top of the
    /// texture), so the .obj's texture lines up as it did in the modelling program
    /// </summary>
    public static ObjModel Load(Stream stream)
    {
        var positions = new List<Vector3>();
        var uvs = new List<Vector2>();
        var normals = new List<Vector3>();
        var model = new ObjModel();
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);

        using var reader = new StreamReader(stream);
        string line;
        while ((line = reader.ReadLine()) != null)
        {
            var parts = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
                continue;
            switch (parts[0])
            {
                case "v":
                    var p = new Vector3(F(parts[1]), F(parts[2]), F(parts[3]));
                    positions.Add(p);
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                    break;
                case "vt":
                    uvs.Add(new Vector2(F(parts[1]), 1 - F(parts[2])));
                    break;
                case "vn":
                    normals.Add(new Vector3(F(parts[1]), F(parts[2]), F(parts[3])));
                    break;
                case "f":
                    var corners = new VertexPositionNormalTexture[parts.Length - 1];
                    for (int i = 1; i < parts.Length; i++)
                        corners[i - 1] = Corner(parts[i], positions, uvs, normals);
                    // a fan from the first corner (the files have triangles and the odd flat quad)
                    for (int i = 1; i + 1 < corners.Length; i++)
                        model.Triangles.Add(FixNormals(new Triangle(corners[0], corners[i], corners[i + 1])));
                    break;
            }
        }
        model.Bounds = new BoundingBox(min, max);
        return model;
    }

    /// <summary>Reads a model from the game's content folder (e.g. "Models/closed_book.obj")</summary>
    public static ObjModel Load(string rootDirectory, string path)
    {
        using var stream = TitleContainer.OpenStream(Path.Combine(rootDirectory, path));
        return Load(stream);
    }

    private static float F(string text) => float.Parse(text, CultureInfo.InvariantCulture);

    private static VertexPositionNormalTexture Corner(string text, List<Vector3> positions, List<Vector2> uvs, List<Vector3> normals)
    {
        // v, v/vt, v//vn or v/vt/vn (1-based; negative counts back from the end)
        var ids = text.Split('/');
        var position = positions[Index(ids[0], positions.Count)];
        var uv = ids.Length > 1 && ids[1].Length > 0 ? uvs[Index(ids[1], uvs.Count)] : Vector2.Zero;
        var normal = ids.Length > 2 && ids[2].Length > 0 ? normals[Index(ids[2], normals.Count)] : Vector3.Zero;
        return new VertexPositionNormalTexture(position, normal, uv);
    }

    private static int Index(string text, int count)
    {
        int i = int.Parse(text, CultureInfo.InvariantCulture);
        return i < 0 ? count + i : i - 1;
    }

    /// <summary>A corner without a normal gets the triangle's own (worked out from its corners)</summary>
    private static Triangle FixNormals(Triangle t)
    {
        if (t.A.Normal != Vector3.Zero && t.B.Normal != Vector3.Zero && t.C.Normal != Vector3.Zero)
            return t;
        var n = Vector3.Cross(t.B.Position - t.A.Position, t.C.Position - t.A.Position);
        n = n == Vector3.Zero ? Vector3.Up : Vector3.Normalize(n);
        return new Triangle(t.A with { Normal = t.A.Normal == Vector3.Zero ? n : t.A.Normal },
            t.B with { Normal = t.B.Normal == Vector3.Zero ? n : t.B.Normal },
            t.C with { Normal = t.C.Normal == Vector3.Zero ? n : t.C.Normal });
    }

    /// <summary>The triangles as a flat vertex list (three per triangle), optionally changed on the way</summary>
    public static VertexPositionNormalTexture[] ToVertices(IEnumerable<Triangle> triangles,
        Func<VertexPositionNormalTexture, VertexPositionNormalTexture> change = null)
    {
        var list = new List<VertexPositionNormalTexture>();
        foreach (var t in triangles)
        {
            list.Add(change != null ? change(t.A) : t.A);
            list.Add(change != null ? change(t.B) : t.B);
            list.Add(change != null ? change(t.C) : t.C);
        }
        return list.ToArray();
    }
}
