using System;
using System.Collections.Generic;
using UnityEngine;
using WfSystem.ResourceManagement;

namespace MODDEV.ClothingOpacity
{
    internal sealed class RegionOpacityTextures
    {
        private const string MainTexture = "_MainTex";
        private const string OutlineTexture = "_OutlineTex";
        private static readonly Dictionary<(string Name, Vector2Int Size), Color32[]> masks =
            new Dictionary<(string, Vector2Int), Color32[]>();

        private readonly Material material;
        private readonly OpacityRegionProfiles.Binding binding;
        private readonly TextureCopy main = new TextureCopy(MainTexture);
        private readonly TextureCopy outline;

        internal RegionOpacityTextures(Material material, OpacityRegionProfiles.Binding binding)
        {
            this.material = material;
            this.binding = binding;
            outline = binding.Outline ? new TextureCopy(OutlineTexture) : null;
        }

        internal bool Apply(ReadOnlySpan<int> percentages, uint colorRevision)
        {
            if (!main.Apply(material, binding, percentages, colorRevision))
            {
                Restore();
                return false;
            }

            if (outline != null)
                outline.Apply(material, binding, percentages, colorRevision);
            return true;
        }

        internal void Restore()
        {
            main.Restore(material);
            outline?.Restore(material);
        }

        internal static bool IsHidden(Color32 mask, uint hidden, int red, int green, int blue)
        {
            int weight = HiddenWeight(red, mask.r) + HiddenWeight(green, mask.g) + HiddenWeight(blue, mask.b);
            return 2 * weight > Math.Max(255, mask.r + mask.g + mask.b);

            int HiddenWeight(int channel, byte value) => channel >= 0 && (hidden & (1u << channel)) != 0 ? value : 0;
        }

        private static Color32[] GetMask(string name, int width, int height)
        {
            var key = (name, new Vector2Int(width, height));
            if (masks.TryGetValue(key, out var pixels))
                return pixels;

            var mask = GameResource.LoadAsset<Texture2D>(name);
            if (mask == null)
                return null;
            try
            {
                var read = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
                try
                {
                    ReadTexture(mask, read, false);
                    pixels = read.GetPixels32();
                    if (masks.Count >= 16)
                        masks.Clear();
                    masks[key] = pixels;
                    return pixels;
                }
                finally
                {
                    UnityEngine.Object.Destroy(read);
                }
            }
            finally
            {
                GameResource.Release(mask);
            }
        }

        internal static bool CheckCoverage(OpacityRegionProfiles.Binding binding, bool[] regions)
        {
            var source = GameResource.LoadAsset<Texture2D>(binding.TextureName);
            if (source == null)
                return false;
            try
            {
                int width = source.width;
                int height = source.height;
#if KCES2
                int limit = GameMain.ConfigManager.system.maxInfColRTextureSize;
                if (limit > 0)
                {
                    width = Math.Min(width, limit);
                    height = Math.Min(height, limit);
                }
#endif
                return ReadMasks(binding, width, height, regions) != null;
            }
            finally
            {
                GameResource.Release(source);
            }
        }

        internal static Color32[][] ReadMasks(OpacityRegionProfiles.Binding binding, int width, int height, bool[] regions)
        {
            var layers = new Color32[binding.Masks.Length][];
            for (int i = 0; i < layers.Length; i++)
            {
                int first = i * 3;
                if (binding.Masks[i] == "_" ||
                    (binding.Channels[first] < 0 && binding.Channels[first + 1] < 0 && binding.Channels[first + 2] < 0))
                    continue;
                layers[i] = GetMask(binding.Masks[i], width, height);
                if (layers[i] == null)
                    return null;
            }

            if (regions == null && layers.Length == 1)
                return layers;
            // Native RGB passes are separable only where at most one pass has a mapped weight.
            for (int pixel = 0; pixel < width * height; pixel++)
            {
                bool occupied = false;
                for (int layer = 0; layer < layers.Length; layer++)
                {
                    if (layers[layer] == null)
                        continue;
                    Color32 mask = layers[layer][pixel];
                    if (!binding.HasMappedWeight(layer, mask))
                        continue;
                    if (occupied)
                        return null;
                    occupied = true;
                    if (regions == null)
                        continue;
                    MarkRegion(layer * 3, mask.r);
                    MarkRegion(layer * 3 + 1, mask.g);
                    MarkRegion(layer * 3 + 2, mask.b);
                }
            }
            return layers;

            void MarkRegion(int index, byte weight)
            {
                int channel = binding.Channels[index];
                if (weight != 0 && channel >= 0)
                    regions[channel] = true;
            }
        }

        private static void ReadTexture(Texture source, Texture2D destination, bool srgb)
        {
            var previous = RenderTexture.active;
            bool previousSrgb = GL.sRGBWrite;
            var buffer = RenderTexture.GetTemporary(destination.width, destination.height, 0, RenderTextureFormat.ARGB32,
                srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
            try
            {
                GL.sRGBWrite = QualitySettings.activeColorSpace == ColorSpace.Linear && srgb;
                Graphics.Blit(source, buffer);
                RenderTexture.active = buffer;
                destination.ReadPixels(new Rect(0, 0, destination.width, destination.height), 0, 0, false);
            }
            finally
            {
                RenderTexture.active = previous;
                GL.sRGBWrite = previousSrgb;
                RenderTexture.ReleaseTemporary(buffer);
            }
        }

        internal static byte ScaleAlpha(byte alpha, Color32 mask, Vector3Int percentages)
        {
            int total = mask.r + mask.g + mask.b;
            int denominator = Math.Max(total, 255) * 100;
            int numerator = mask.r * percentages.x + mask.g * percentages.y + mask.b * percentages.z +
                Math.Max(255 - total, 0) * 100;
            return (byte)((alpha * numerator + denominator / 2) / denominator);
        }

        private sealed class TextureCopy
        {
            private readonly string property;
            private Texture source;
            private Texture2D copy;
            private Color32[] originalPixels;
            private Color32[] outputPixels;
            private readonly int[] lastPercentages = new int[OpacityRegionProfiles.Names.Length];
            private Color32[][] maskLayers;
            private uint lastColorRevision;
            private uint lastTextureUpdate;
            private float nextRefresh;

            internal TextureCopy(string property) => this.property = property;

            internal bool Apply(Material material, OpacityRegionProfiles.Binding binding, ReadOnlySpan<int> percentages,
                uint colorRevision)
            {
                if (!material.HasTexture(property))
                {
                    Restore(material);
                    return false;
                }

                var current = material.GetTexture(property);
                if (current != copy || copy == null)
                {
                    Restore(material);
                    source = current;
                }
                if (source == null || (source is RenderTexture sourceRender && !sourceRender.IsCreated()))
                    return false;

                bool reload = originalPixels == null || lastColorRevision != colorRevision ||
                    lastTextureUpdate != source.updateCount;
                if (!reload && percentages.SequenceEqual(lastPercentages))
                    return true;
                if (Time.realtimeSinceStartup < nextRefresh)
                    return copy != null;

                if (maskLayers == null)
                    maskLayers = ReadMasks(binding, source.width, source.height, null);
                if (maskLayers == null)
                    return false;

                if (copy == null)
                {
                    copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, source.mipmapCount > 1,
                        !source.isDataSRGB)
                    {
                        name = "MODDEV region opacity " + property,
                        wrapModeU = source.wrapModeU,
                        wrapModeV = source.wrapModeV,
                        filterMode = source.filterMode,
                        anisoLevel = source.anisoLevel
                    };
                }

                if (reload)
                {
                    ReadTexture(source, copy, source.isDataSRGB);
                    originalPixels = copy.GetPixels32();
                    if (outputPixels == null || outputPixels.Length != originalPixels.Length)
                        outputPixels = new Color32[originalPixels.Length];
                    lastColorRevision = colorRevision;
                    lastTextureUpdate = source.updateCount;
                }

                Span<Vector3Int> layerValues = stackalloc Vector3Int[maskLayers.Length];
                for (int layer = 0; layer < layerValues.Length; layer++)
                {
                    int channel = layer * 3;
                    int r = binding.Channels[channel];
                    int g = binding.Channels[channel + 1];
                    int b = binding.Channels[channel + 2];
                    layerValues[layer] = new Vector3Int(r < 0 ? 100 : percentages[r],
                        g < 0 ? 100 : percentages[g], b < 0 ? 100 : percentages[b]);
                }

                for (int pixel = 0; pixel < originalPixels.Length; pixel++)
                {
                    var color = originalPixels[pixel];
                    for (int layer = 0; layer < maskLayers.Length; layer++)
                    {
                        if (maskLayers[layer] == null)
                            continue;
                        var mask = maskLayers[layer][pixel];
                        if (!binding.HasMappedWeight(layer, mask))
                            continue;
                        color.a = ScaleAlpha(color.a, mask, layerValues[layer]);
                        break;
                    }
                    outputPixels[pixel] = color;
                }

                copy.SetPixels32(outputPixels);
                copy.Apply(copy.mipmapCount > 1, false);
                material.SetTexture(property, copy);
                percentages.CopyTo(lastPercentages);
                nextRefresh = Time.realtimeSinceStartup + 0.075f;
                return true;
            }

            internal void Restore(Material material)
            {
                if (copy != null)
                {
                    if (material != null && material.HasTexture(property) && material.GetTexture(property) == copy)
                        material.SetTexture(property, source);
                    UnityEngine.Object.Destroy(copy);
                }
                source = null;
                copy = null;
                originalPixels = null;
                outputPixels = null;
                maskLayers = null;
                nextRefresh = 0;
            }
        }

    }
}
