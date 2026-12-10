using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Parts;
using UnityEngine;

namespace MODDEV.ClothingOpacity
{
    internal static class OpacityRegionProfiles
    {
        internal const string TrainingMenu = "crc2_dress173_wear_i_.menu";
        internal static readonly string[] Names = Enumerable.Range('A', 26).Select(letter => "Color" + (char)letter).ToArray();

        private static readonly Dictionary<string, Binding[]> Profiles = new Dictionary<string, Binding[]>(StringComparer.OrdinalIgnoreCase)
        {
            [TrainingMenu] = new[] { new Binding(0, "crc2_dress173_wear_id.tex", 3) },
            ["crc2_dress028_mizugi_i_.menu"] = new[]
            {
                new Binding(0, "crc2_dress028_mizugi_1_id1.tex", 1),
                new Binding(1, "crc2_dress028_mizugi_2_id2.tex", 3)
            },
            ["crc2_dress142_mizugi_bottom_i_.menu"] = new[] { new Binding(0, "crc2_dress142_mizugi_bottom_id1.tex", 2) },
            ["crc2_dress201_mizugi_bottom_i_.menu"] = new[] { new Binding(0, "crc2_dress201_mizugi_bottom_id.tex", 2) },
            ["crc2_dress209_mizugi_bottom_i_.menu"] = new[] { new Binding(0, "crc2_dress209_mizugi_bottom_id.tex", 3) },
            ["crc2_underwear001_bra_i_.menu"] = new[] { new Binding(0, "crc2_underwear001_bra_id.tex", 2) },
            ["crc2_underwear001_pants_i_.menu"] = new[]
            {
                new Binding(0, "crc2_underwear001_pants_1_id.tex", 2),
                new Binding(1, "crc2_underwear001_pants_2_id.tex", 2)
            },
            ["crc2_underwear022_pants_i_.menu"] = new[] { new Binding(0, "crc2_underwear022_pants_id1.tex", 3) },
            ["crc2_dress203_z1_mizugi_bottom_i_.menu"] = new[]
            {
                new Binding(0, "crc2_dress203_z1_mizugi_bottom_1_id.tex", 2),
                new Binding(1, "crc2_dress203_z1_mizugi_bottom_2_id.tex", 2)
            },
            ["crc2_dress203_z4_mizugi_bottom_i_.menu"] = new[]
            {
                new Binding(0, "crc2_dress203_z4_mizugi_bottom_1_id.tex", 2),
                new Binding(1, "crc2_dress203_z4_mizugi_bottom_2_id.tex", 2)
            },
            ["crc2_dress235_mizugi_bottom_i_.menu"] = new[]
            {
                new Binding(0, "crc2_dress235_mizugi_bottom_1_id.tex", 3),
                new Binding(1, "crc2_dress235_mizugi_bottom_2_id.tex", 3)
            },
            ["crc2_mizugi009_i_.menu"] = new[] { new Binding(0, "crc2_mizugi009_id1.tex", 2) },
            ["crc2_underwear002_bra_i_.menu"] = new[]
            {
                new Binding(0, "crc2_underwear002_bra_1_id.tex", 3),
                new Binding(1, "crc2_underwear002_bra_2_id.tex", 3)
            },
            ["crc2_underwear002_pants_i_.menu"] = new[] { new Binding(0, "crc2_underwear002_pants_id.tex", 2) },
            ["crc2_underwear023_pants_i_.menu"] = new[] { new Binding(0, "crc2_underwear023_pants_id1.tex", 3) },
            ["crc2_underwear024_bra_i_.menu"] = new[] { new Binding(0, "crc2_underwear024_bra_id.tex", 3) },
            ["crc2_underwear024_pants1_i_.menu"] = new[] { new Binding(0, "crc2_underwear024_pants1_id.tex", 3) },
            ["crc2_underwear024_pants2_i_.menu"] = new[] { new Binding(0, "crc2_underwear024_pants2_id.tex", 3) },
            ["crc2_underwear025_bra_i_.menu"] = new[] { new Binding(0, "crc2_underwear025_bra_id.tex", 3) },
            ["crc2_underwear025_pants_i_.menu"] = new[] { new Binding(0, "crc2_underwear025_pants_id.tex", 2) },
            ["crc2_underwear027_bra_i_.menu"] = new[] { new Binding(0, "crc2_underwear027_bra_id1.tex", 2) },
            ["crc2_underwear027_pants1_i_.menu"] = new[] { new Binding(0, "crc2_underwear027_pants1_id1.tex", 2) },
            ["crc2_underwear027_pants2_i_.menu"] = new[] { new Binding(0, "crc2_underwear027_pants2_id1.tex", 2) },
            ["crc2_underwear028_bra_i_.menu"] = new[]
            {
                new Binding(0, "crc2_underwear028_bra_1_id.tex", 2),
                new Binding(1, "crc2_underwear028_bra_2_id.tex", 2),
                new Binding(2, "crc2_underwear028_bra_3_id.tex", 2)
            },
            ["crc2_underwear028_pants_i_.menu"] = new[]
            {
                new Binding(0, "crc2_underwear028_pants_1_id.tex", 2),
                new Binding(1, "crc2_underwear028_pants_2_id.tex", 2)
            },
        };

        internal static Binding[] Match(Menu menu, bool automatic, out string model)
        {
            var verified = MatchVerified(menu, out model);
            if (!automatic || menu == null)
                return verified;
            var inferred = MatchForSlot(menu, menu.category.ToString(), out string inferredModel);
            if (inferred == null)
            {
                var modelSlots = menu.commandList?.TakeWhile(command => command.type != Menu.Command.Type.endcommand)
                    .Where(command => command.type == Menu.Command.Type.additem && command.args?.Length >= 1)
                    .Select(command => ModelSlot(command, menu)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (modelSlots?.Length == 1)
                    inferred = MatchForSlot(menu, modelSlots[0], out inferredModel);
            }
            if (verified == null)
            {
                model = inferredModel;
                return inferred;
            }
            if (inferred == null || !string.Equals(model, inferredModel, StringComparison.OrdinalIgnoreCase))
                return verified;
            return verified.Concat(inferred.Where(binding => verified.All(item => item.Material != binding.Material))).ToArray();
        }

        internal static Binding[] MatchForSlot(Menu menu, string slot, out string model)
        {
            model = null;
            if (menu?.commandList == null)
                return null;
            var commands = menu.commandList.TakeWhile(command => command.type != Menu.Command.Type.endcommand).ToArray();
            var models = commands.Where(command => command.type == Menu.Command.Type.additem &&
                command.args?.Length >= 1 && string.Equals(ModelSlot(command, menu), slot, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (models.Length != 1)
                return null;
            model = models[0].args[0];

            // Native RGB lookup indexes the shared definition list, not the order of the texture command's tags.
            var colors = new List<string>();
            var bindings = new Dictionary<int, Binding>();
            var seenMaterials = new HashSet<int>();
            foreach (var command in commands)
            {
                var args = command.args;
                if (args == null || args.Length == 0 || !string.Equals(args[0], slot, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (command.type == Menu.Command.Type.partcolordef)
                {
                    if (args.Length % 2 == 0)
                        return null;
                    for (int index = 1; index < args.Length; index += 2)
                        if (!colors.Contains(args[index]))
                            colors.Add(args[index]);
                    continue;
                }
                if (!IsColorTexture(command) || args[2] != "_MainTex" ||
                    !int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out int material))
                    continue;
                if (!seenMaterials.Add(material))
                {
                    bindings.Remove(material);
                    continue;
                }
                if (command.type != Menu.Command.Type.partcolorrgb || args.Length < 6)
                    continue;

                string[] masks = args[4].Split('&');
                if (masks.Length > (Names.Length + 2) / 3 || masks.Any(string.IsNullOrWhiteSpace) ||
                    masks.All(name => name == "_"))
                    continue;

                var channels = Enumerable.Repeat(-1, masks.Length * 3).ToArray();
                bool valid = true;
                foreach (string tag in args.Skip(5))
                {
                    string name = ColorName(tag);
                    int position = colors.IndexOf(name);
                    if (position < 0 || position >= channels.Length || masks[position / 3] == "_")
                    {
                        valid = false;
                        break;
                    }
                    channels[position] = Array.IndexOf(Names, name);
                }
                if (!valid || !channels.Any(channel => channel >= 0))
                    continue;

                bool outline = MatchesOutline(commands, args);
                bindings.Add(material, new Binding(material, args[3], masks, channels, outline));
            }

            if (bindings.Count == 0)
                return null;
            return bindings.Values.ToArray();
        }

        private static string ModelSlot(Menu.Command command, Menu menu) =>
            command.args.Length >= 2 ? command.args[1] : menu.category.ToString();

        private static string ColorName(string tag)
        {
            int delimiter = tag.IndexOf(':');
            return delimiter < 0 ? tag : tag.Substring(0, delimiter);
        }

        private static bool IsColorTexture(Menu.Command command) =>
            (command.type == Menu.Command.Type.partcolorrgb || command.type == Menu.Command.Type.partcolor) &&
            command.args?.Length >= 3;

        private static bool MatchesOutline(Menu.Command[] commands, string[] main)
        {
            var outlines = commands.Where(command => IsColorTexture(command) && command.args[0] == main[0] &&
                command.args[1] == main[1] && command.args[2] == "_OutlineTex").ToArray();
            return outlines.Length == 1 && outlines[0].type == Menu.Command.Type.partcolorrgb &&
                outlines[0].args.Length >= 6 && outlines[0].args[4] == main[4] &&
                outlines[0].args.Skip(5).Select(ColorName).SequenceEqual(main.Skip(5).Select(ColorName));
        }

        private static Binding[] MatchVerified(Menu menu, out string model)
        {
            model = null;
            if (menu?.fileName == null || !Profiles.TryGetValue(menu.fileName, out var verified) || menu.commandList == null)
                return null;

            string slot = menu.category.ToString();
            var commands = menu.commandList.TakeWhile(command => command.type != Menu.Command.Type.endcommand).ToArray();
            var models = commands.Where(command => command.type == Menu.Command.Type.additem).ToArray();
            if (models.Length != 1 || models[0].args.Length != 2 || models[0].args[1] != slot)
                return null;

            var matched = new Binding[verified.Length];
            for (int index = 0; index < verified.Length; index++)
            {
                var binding = verified[index];
                if (!MatchesTexture(commands, binding, slot, "_MainTex"))
                    return null;
                matched[index] = new Binding(binding.Material, binding.Masks[0], binding.ChannelCount,
                    MatchesTexture(commands, binding, slot, "_OutlineTex"));
            }
            model = models[0].args[0];
            return matched;
        }

        private static bool MatchesTexture(Menu.Command[] commands, Binding binding, string slot, string texture)
        {
            string index = binding.Material.ToString(CultureInfo.InvariantCulture);
            var matches = commands.Where(command =>
                (command.type == Menu.Command.Type.partcolorrgb || command.type == Menu.Command.Type.partcolor) &&
                command.args.Length >= 3 && command.args[0] == slot && command.args[1] == index &&
                command.args[2] == texture).ToArray();
            return matches.Length == 1 && matches[0].type == Menu.Command.Type.partcolorrgb &&
                matches[0].args.Length == 5 + binding.ChannelCount && matches[0].args[4] == binding.Masks[0] &&
                matches[0].args.Skip(5).SequenceEqual(Names.Take(binding.ChannelCount));
        }

        internal sealed class Binding
        {
            internal Binding(int material, string maskName, int channelCount, bool outline = false)
                : this(material, null, new[] { maskName }, Enumerable.Range(0, 3)
                    .Select(channel => channel < channelCount ? channel : -1).ToArray(), outline)
            {
                ChannelCount = channelCount;
            }

            internal Binding(int material, string textureName, string[] masks, int[] channels, bool outline)
            {
                Material = material;
                TextureName = textureName;
                Masks = masks;
                Channels = channels;
                Outline = outline;
            }

            internal int Material { get; }
            internal string TextureName { get; }
            internal string[] Masks { get; }
            internal int[] Channels { get; }
            internal int ChannelCount { get; }
            internal bool Outline { get; }

            internal bool HasAdjustment(ReadOnlySpan<int> values)
            {
                foreach (int channel in Channels)
                    if (channel >= 0 && values[channel] < 100)
                        return true;
                return false;
            }

            internal bool HasHiddenRegion(uint hidden)
            {
                foreach (int channel in Channels)
                    if (channel >= 0 && (hidden & (1u << channel)) != 0)
                        return true;
                return false;
            }

            internal bool HasMappedWeight(int layer, Color32 mask)
            {
                int first = layer * 3;
                return (Channels[first] >= 0 && mask.r != 0) ||
                    (Channels[first + 1] >= 0 && mask.g != 0) ||
                    (Channels[first + 2] >= 0 && mask.b != 0);
            }
        }
    }
}
