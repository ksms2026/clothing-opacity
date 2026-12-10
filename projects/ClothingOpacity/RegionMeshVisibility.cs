using System;
using System.Collections.Generic;
using UnityEngine;

namespace MODDEV.ClothingOpacity
{
    internal sealed class RegionMeshVisibility
    {
        private readonly List<Section> sections = new List<Section>();
        private int nativeUpdates;

        internal RegionMeshVisibility(Mesh mesh, int[][] nativeTriangles, MaterialMgr materials,
            Func<int, OpacityRegionProfiles.Binding> getBinding, uint hidden)
        {
            Mesh = mesh;
            Hidden = hidden;
            if (!mesh.isReadable)
                throw new InvalidOperationException("The garment mesh is not readable.");
            var uv = mesh.uv;
            if (uv.Length != mesh.vertexCount)
                throw new InvalidOperationException("The garment's UV0 is unavailable.");

            int count = Math.Min(mesh.subMeshCount, materials.GetMaterialCount());
            for (int index = 0; index < count; index++)
            {
                var binding = getBinding(index);
                if (binding == null || !binding.HasHiddenRegion(hidden))
                    continue;

                var material = materials.GetMaterial(index);
                if (material == null || !material.HasTexture("_MainTex") || mesh.GetTopology(index) != MeshTopology.Triangles)
                    throw new InvalidOperationException("The garment's material and triangle submesh do not match.");
                var texture = material.GetTexture("_MainTex");
                if (texture == null || (texture is RenderTexture renderTexture && !renderTexture.IsCreated()))
                    throw new InvalidOperationException("The garment texture is unavailable.");

                var mask = new HiddenUvMask(binding, texture.width, texture.height, hidden);
                var scale = material.GetTextureScale("_MainTex");
                var offset = material.GetTextureOffset("_MainTex");
                int[] triangles = mesh.GetTriangles(index);
                var removed = new HashSet<(int, int, int)>();
                Classify(nativeTriangles != null && index < nativeTriangles.Length ? nativeTriangles[index] : null);
                Classify(triangles);
                if (removed.Count > 0)
                    sections.Add(new Section(index, removed));

                void Classify(int[] indices)
                {
                    if (indices == null)
                        return;
                    for (int i = 0; i + 2 < indices.Length; i += 3)
                    {
                        int a = indices[i];
                        int b = indices[i + 1];
                        int c = indices[i + 2];
                        if (a == b || b == c || a == c || removed.Contains((a, b, c)))
                            continue;
                        if (mask.Touches(Vector2.Scale(uv[a], scale) + offset, Vector2.Scale(uv[b], scale) + offset,
                            Vector2.Scale(uv[c], scale) + offset, texture.wrapModeU, texture.wrapModeV))
                            removed.Add((a, b, c));
                    }
                }
            }
        }

        internal Mesh Mesh { get; }
        internal uint Hidden { get; }

        internal void Apply()
        {
            if (Mesh == null)
                return;
            foreach (var section in sections)
                section.Apply(Mesh);
        }

        internal void Restore()
        {
            if (Mesh == null)
                return;
            foreach (var section in sections)
                section.Restore(Mesh);
        }

        internal void BeginNativeUpdate()
        {
            if (nativeUpdates++ == 0)
                Restore();
        }

        internal void EndNativeUpdate()
        {
            if (--nativeUpdates == 0)
                Apply();
        }

        private sealed class Section
        {
            private readonly int index;
            private readonly HashSet<(int, int, int)> removed;
            private int[] original;
            private int baseVertex;

            internal Section(int index, HashSet<(int, int, int)> removed)
            {
                this.index = index;
                this.removed = removed;
            }

            internal void Apply(Mesh mesh)
            {
                if (original != null || index >= mesh.subMeshCount)
                    return;
                var triangles = mesh.GetTriangles(index, false);
                baseVertex = (int)mesh.GetBaseVertex(index);
                var visible = new List<int>(triangles.Length);
                for (int i = 0; i + 2 < triangles.Length; i += 3)
                {
                    int a = triangles[i];
                    int b = triangles[i + 1];
                    int c = triangles[i + 2];
                    if (!removed.Contains((a + baseVertex, b + baseVertex, c + baseVertex)))
                    {
                        visible.Add(a);
                        visible.Add(b);
                        visible.Add(c);
                    }
                }
                if (visible.Count == triangles.Length)
                    return;
                mesh.SetTriangles(visible, index, false, baseVertex);
                original = triangles;
            }

            internal void Restore(Mesh mesh)
            {
                if (original == null)
                    return;
                if (index < mesh.subMeshCount)
                    mesh.SetTriangles(original, index, false, baseVertex);
                original = null;
            }
        }
    }

    internal sealed class HiddenUvMask
    {
        private readonly int width;
        private readonly int height;
        private readonly int stride;
        private readonly int[] coverage;

        internal HiddenUvMask(OpacityRegionProfiles.Binding binding, int width, int height, uint hidden)
        {
            this.width = width;
            this.height = height;
            stride = width + 1;
            coverage = new int[checked(stride * (height + 1))];
            var layers = RegionOpacityTextures.ReadMasks(binding, width, height, null);
            if (layers == null)
                throw new InvalidOperationException("The garment's color masks could not be separated.");
            for (int y = 0; y < height; y++)
            {
                int row = 0;
                for (int x = 0; x < width; x++)
                {
                    int pixel = y * width + x;
                    for (int layer = 0; layer < layers.Length; layer++)
                    {
                        if (layers[layer] == null)
                            continue;
                        var mask = layers[layer][pixel];
                        if (!binding.HasMappedWeight(layer, mask))
                            continue;
                        int first = layer * 3;
                        if (RegionOpacityTextures.IsHidden(mask, hidden, binding.Channels[first],
                            binding.Channels[first + 1], binding.Channels[first + 2]))
                            row++;
                        break;
                    }
                    int cell = (y + 1) * stride + x + 1;
                    coverage[cell] = coverage[cell - stride] + row;
                }
            }
        }

        internal bool Touches(Vector2 a, Vector2 b, Vector2 c, TextureWrapMode wrapU, TextureWrapMode wrapV)
        {
            if (coverage[coverage.Length - 1] == 0)
                return false;

            var scale = new Vector2(width, height);
            if (!ValidUv(a) || !ValidUv(b) || !ValidUv(c))
                throw new InvalidOperationException("The garment's tiled UV coordinates are outside the supported range.");
            var triangle = new Triangle(Vector2.Scale(a, scale), Vector2.Scale(b, scale), Vector2.Scale(c, scale));
            int left = (int)Math.Floor(triangle.MinX);
            int bottom = (int)Math.Floor(triangle.MinY);
            int right = (int)Math.Ceiling(triangle.MaxX);
            int top = (int)Math.Ceiling(triangle.MaxY);
            right = Math.Max(right, left + 1);
            top = Math.Max(top, bottom + 1);
            if (left >= 0 && bottom >= 0 && right <= width && top <= height)
                return Search(triangle, left, bottom, right, top);

            // Most garment UVs occupy the base tile. Treat small seam excursions using the texture's
            // actual wrap mode, with a bound on work for malformed or excessively tiled UVs.
            if ((long)(right - left) * (top - bottom) > 16L * width * height)
                throw new InvalidOperationException("The garment's tiled UV range is too large.");
            for (int y = bottom; y < top; y++)
            {
                int maskY = Wrap(y, height, wrapV);
                for (int x = left; x < right; x++)
                {
                    int maskX = Wrap(x, width, wrapU);
                    if (Sum(maskX, maskY, maskX + 1, maskY + 1) != 0 && triangle.Intersects(x, y, x + 1, y + 1))
                        return true;
                }
            }
            return false;
        }

        private static bool ValidUv(Vector2 uv) => Math.Abs(uv.x) <= 16f && Math.Abs(uv.y) <= 16f;

        private static int Wrap(int index, int size, TextureWrapMode mode)
        {
            if (mode == TextureWrapMode.Clamp)
                return Mathf.Clamp(index, 0, size - 1);
            if (mode == TextureWrapMode.MirrorOnce)
                return Mathf.Clamp(index < 0 ? -index - 1 : index, 0, size - 1);
            int period = mode == TextureWrapMode.Mirror ? 2 * size : size;
            int wrapped = index % period;
            if (wrapped < 0)
                wrapped += period;
            return wrapped < size ? wrapped : period - wrapped - 1;
        }

        private int Sum(int left, int bottom, int right, int top) =>
            coverage[top * stride + right] - coverage[top * stride + left] -
            coverage[bottom * stride + right] + coverage[bottom * stride + left];

        private bool Search(Triangle triangle, int left, int bottom, int right, int top)
        {
            int hidden = Sum(left, bottom, right, top);
            if (hidden == 0 || !triangle.Intersects(left, bottom, right, top))
                return false;
            if (hidden == (right - left) * (top - bottom))
                return true;

            if (right - left >= top - bottom)
            {
                int middle = left + (right - left) / 2;
                return Search(triangle, left, bottom, middle, top) || Search(triangle, middle, bottom, right, top);
            }
            int center = bottom + (top - bottom) / 2;
            return Search(triangle, left, bottom, right, center) || Search(triangle, left, center, right, top);
        }

        private readonly struct Triangle
        {
            private readonly Vector2 a;
            private readonly Vector2 b;
            private readonly Vector2 c;
            private readonly float winding;

            internal Triangle(Vector2 a, Vector2 b, Vector2 c)
            {
                this.a = a;
                this.b = b;
                this.c = c;
                winding = Cross(b - a, c - a) < 0f ? -1f : 1f;
            }

            internal float MinX => Math.Min(a.x, Math.Min(b.x, c.x));
            internal float MinY => Math.Min(a.y, Math.Min(b.y, c.y));
            internal float MaxX => Math.Max(a.x, Math.Max(b.x, c.x));
            internal float MaxY => Math.Max(a.y, Math.Max(b.y, c.y));

            internal bool Intersects(int left, int bottom, int right, int top) =>
                MaxX >= left && MinX <= right && MaxY >= bottom && MinY <= top &&
                FacesBox(a, b, left, bottom, right, top) &&
                FacesBox(b, c, left, bottom, right, top) &&
                FacesBox(c, a, left, bottom, right, top);

            private bool FacesBox(Vector2 from, Vector2 to, int left, int bottom, int right, int top)
            {
                var edge = (to - from) * winding;
                float x = edge.y > 0f ? left : right;
                float y = edge.x < 0f ? bottom : top;
                return Cross(edge, new Vector2(x, y) - from) >= 0f;
            }

            private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
        }
    }
}
