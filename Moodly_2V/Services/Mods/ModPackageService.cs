using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Maui.Storage;

namespace Moodly_2V.Services.Mods
{
    public sealed record InstalledMod(string Id, string Name, string Version, string[] Features);
    public sealed record ModQuiz(string Id, string Title, string Question, string Answer);

    public static class ModPackageService
    {
        private const long MaxArchiveBytes = 20 * 1024 * 1024;
        private const long MaxExpandedBytes = 32 * 1024 * 1024;
        private const int MaxFiles = 64;
        private const int MaxManifestBytes = 256 * 1024;
        private static readonly Regex IdPattern = new("^[a-z0-9][a-z0-9._-]{0,63}$", RegexOptions.Compiled);
        private static readonly Regex AssetPattern = new("^assets/[A-Za-z0-9._-]+\\.(png|jpe?g)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly string[] AllowedFeatures = { "themes", "sprites", "texts", "minigames" };
        private static readonly object CacheLock = new();
        private static IReadOnlyList<CachedMod>? _cache;

        private static string ModsDirectory => Path.Combine(FileSystem.AppDataDirectory, "Mods");

        public static IReadOnlyList<InstalledMod> GetInstalledMods()
            => LoadMods().Select(mod => mod.Info).ToArray();

        public static string? GetTextOverride(string key, string language)
        {
            foreach (CachedMod mod in LoadMods())
            {
                if (!mod.Manifest.TryGetProperty("texts", out JsonElement texts) ||
                    !texts.TryGetProperty(key, out JsonElement value))
                    continue;

                if (value.ValueKind == JsonValueKind.String)
                    return value.GetString();
                if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty(language, out JsonElement localized))
                    return localized.GetString();
            }
            return null;
        }

        public static string? GetThemeColor(string key)
        {
            foreach (CachedMod mod in LoadMods())
                if (mod.Manifest.TryGetProperty("themes", out JsonElement themes) &&
                    themes.TryGetProperty(key, out JsonElement value))
                    return value.GetString();
            return null;
        }

        public static string? ResolveSprite(string mood, string filename)
        {
            foreach (CachedMod mod in LoadMods())
            {
                if (!mod.Manifest.TryGetProperty("sprites", out JsonElement sprites)) continue;
                if (!sprites.TryGetProperty(mood, out JsonElement asset) &&
                    !sprites.TryGetProperty(filename, out asset))
                    continue;

                string path = Path.Combine(mod.Directory, asset.GetString()!.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(path)) return path;
            }
            return null;
        }

        public static IReadOnlyList<ModQuiz> GetMiniGames()
        {
            var games = new List<ModQuiz>();
            foreach (CachedMod mod in LoadMods())
            {
                if (!mod.Manifest.TryGetProperty("minigames", out JsonElement section)) continue;
                foreach (JsonProperty item in section.EnumerateObject())
                {
                    string[] parts = item.Value.GetString()!.Split('|', 3, StringSplitOptions.TrimEntries);
                    games.Add(new ModQuiz($"{mod.Info.Id}:{item.Name}", parts[0], parts[1], parts[2]));
                }
            }
            return games;
        }

        private static IReadOnlyList<CachedMod> LoadMods()
        {
            lock (CacheLock)
            {
                if (_cache != null) return _cache;

                var mods = new List<CachedMod>();
                if (Directory.Exists(ModsDirectory))
                {
                    foreach (string directory in Directory.EnumerateDirectories(ModsDirectory).OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
                    {
                        string manifestPath = Path.Combine(directory, "manifest.json");
                        if (!File.Exists(manifestPath)) continue;

                        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(manifestPath));
                        JsonElement root = document.RootElement;
                        var info = new InstalledMod(
                            RequiredString(root, "id", 64),
                            RequiredString(root, "name", 100),
                            RequiredString(root, "version", 32),
                            GetFeatures(root));
                        mods.Add(new CachedMod(info, root.Clone(), directory));
                    }
                }

                _cache = mods;
                return _cache;
            }
        }

        private static void InvalidateCache()
        {
            lock (CacheLock) _cache = null;
        }

        public static async Task<InstalledMod> InstallAsync(FileResult selectedFile)
        {
            ArgumentNullException.ThrowIfNull(selectedFile);
            Directory.CreateDirectory(ModsDirectory);

            string stagingDirectory = Path.Combine(ModsDirectory, ".staging-" + Guid.NewGuid().ToString("N"));
            string? backupDirectory = null;
            try
            {
                await using Stream source = await selectedFile.OpenReadAsync();
                string temporaryArchive = Path.Combine(ModsDirectory, ".package-" + Guid.NewGuid().ToString("N"));
                ModManifest manifest;
                try
                {
                    await CopyBoundedAsync(source, temporaryArchive, MaxArchiveBytes);
                    using var archiveFile = File.OpenRead(temporaryArchive);
                    using var archive = new ZipArchive(archiveFile, ZipArchiveMode.Read);
                    manifest = ValidateAndExtract(archive, stagingDirectory);
                }
                finally
                {
                    if (File.Exists(temporaryArchive)) File.Delete(temporaryArchive);
                }

                string destination = Path.Combine(ModsDirectory, manifest.Id);
                if (Directory.Exists(destination))
                {
                    backupDirectory = Path.Combine(ModsDirectory, ".backup-" + Guid.NewGuid().ToString("N"));
                    Directory.Move(destination, backupDirectory);
                }

                try
                {
                    Directory.Move(stagingDirectory, destination);
                }
                catch
                {
                    if (backupDirectory != null && Directory.Exists(backupDirectory))
                        Directory.Move(backupDirectory, destination);
                    throw;
                }

                if (backupDirectory != null && Directory.Exists(backupDirectory))
                    Directory.Delete(backupDirectory, recursive: true);

                InvalidateCache();
                return new InstalledMod(manifest.Id, manifest.Name, manifest.Version, manifest.Features);
            }
            finally
            {
                if (Directory.Exists(stagingDirectory)) Directory.Delete(stagingDirectory, recursive: true);
            }
        }

        public static void Remove(string id)
        {
            if (!IdPattern.IsMatch(id)) throw new InvalidDataException("Invalid mod id.");
            string root = Path.GetFullPath(ModsDirectory) + Path.DirectorySeparatorChar;
            string directory = Path.GetFullPath(Path.Combine(ModsDirectory, id));
            if (!directory.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Invalid mod path.");
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            InvalidateCache();
        }

        private static ModManifest ValidateAndExtract(ZipArchive archive, string stagingDirectory)
        {
            if (archive.Entries.Count is 0 or > MaxFiles)
                throw new InvalidDataException("The package contains an invalid number of files.");

            long expandedBytes = 0;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ZipArchiveEntry? manifestEntry = null;
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                string path = entry.FullName;
                if (string.IsNullOrWhiteSpace(path) || path.Contains('\\') || path.StartsWith('/') ||
                    path.Split('/').Any(part => part is "" or "." or ".."))
                    throw new InvalidDataException("The package contains an unsafe path.");
                if (!seen.Add(path)) throw new InvalidDataException("The package contains duplicate paths.");
                if (entry.Length < 0 || entry.Length > MaxExpandedBytes)
                    throw new InvalidDataException("A package file is too large.");
                expandedBytes += entry.Length;
                if (expandedBytes > MaxExpandedBytes)
                    throw new InvalidDataException("The package expands beyond the allowed size.");

                int unixFileType = (entry.ExternalAttributes >> 16) & 0xF000;
                if (unixFileType == 0xA000)
                    throw new InvalidDataException("Symbolic links are not allowed in mod packages.");

                if (path == "manifest.json")
                {
                    if (entry.Length > MaxManifestBytes)
                        throw new InvalidDataException("The mod manifest is too large.");
                    manifestEntry = entry;
                }
                else if (!AssetPattern.IsMatch(path))
                {
                    throw new InvalidDataException("Only a manifest and PNG/JPEG assets are allowed. Executable or unsupported content was found.");
                }
            }

            if (manifestEntry == null) throw new InvalidDataException("The package has no manifest.json.");
            ModManifest manifest;
            using (Stream stream = manifestEntry.Open())
            using (JsonDocument document = JsonDocument.Parse(stream))
                manifest = ParseManifest(document.RootElement);

            ValidateSpriteReferences(manifest.Json, seen);

            Directory.CreateDirectory(stagingDirectory);
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                if (entry.FullName == "manifest.json") continue;
                string target = Path.Combine(stagingDirectory, entry.FullName.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using Stream input = entry.Open();
                using FileStream output = File.Create(target);
                input.CopyTo(output);
            }

            File.WriteAllText(Path.Combine(stagingDirectory, "manifest.json"), manifest.Json);
            return manifest;
        }

        private static ModManifest ParseManifest(JsonElement root)
        {
            if (root.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("The manifest must be a JSON object.");

            string id = RequiredString(root, "id", 64);
            if (!IdPattern.IsMatch(id)) throw new InvalidDataException("The mod id may contain only lowercase letters, digits, dot, underscore and hyphen.");
            string name = RequiredString(root, "name", 100);
            string version = RequiredString(root, "version", 32);
            var features = new List<string>();
            var properties = new HashSet<string>(StringComparer.Ordinal);

            foreach (JsonProperty property in root.EnumerateObject())
            {
                if (!properties.Add(property.Name))
                    throw new InvalidDataException($"Duplicate manifest property: {property.Name}.");
                if (property.Name is "id" or "name" or "version") continue;
                if (!AllowedFeatures.Contains(property.Name, StringComparer.Ordinal))
                    throw new InvalidDataException($"Unsupported manifest property: {property.Name}.");
                if (property.Value.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException($"The {property.Name} section must be an object.");

                ValidateContentSection(property.Name, property.Value);
                features.Add(property.Name);
            }

            if (features.Count == 0)
                throw new InvalidDataException("The package contains no supported content. Add themes, sprites, texts or minigames.");

            return new ModManifest(id, name, version, features.ToArray(), root.GetRawText());
        }

        private static void ValidateContentSection(string feature, JsonElement section)
        {
            if (section.EnumerateObject().Count() is 0 or > 100)
                throw new InvalidDataException($"The {feature} section must contain between 1 and 100 items.");

            foreach (JsonProperty item in section.EnumerateObject())
            {
                if (item.Name.Length is 0 or > 80)
                    throw new InvalidDataException($"Invalid {feature} entry name.");

                if (feature == "texts")
                {
                    if (item.Value.ValueKind == JsonValueKind.String)
                    {
                        ValidateText(item.Value.GetString());
                    }
                    else if (item.Value.ValueKind == JsonValueKind.Object)
                    {
                        int translationCount = 0;
                        foreach (JsonProperty translation in item.Value.EnumerateObject())
                        {
                            if (translation.Name is not "ru" and not "en" and not "be" || translation.Value.ValueKind != JsonValueKind.String)
                                throw new InvalidDataException("Text translations may only use ru, en and be string values.");
                            ValidateText(translation.Value.GetString());
                            translationCount++;
                        }
                        if (translationCount == 0)
                            throw new InvalidDataException("A localized text entry must contain at least one translation.");
                    }
                    else
                    {
                        throw new InvalidDataException("Text entries must be strings or localized string objects.");
                    }
                }
                else if (feature == "sprites")
                {
                    string value = item.Value.ValueKind == JsonValueKind.String ? item.Value.GetString() ?? string.Empty : string.Empty;
                    string[] moods = { "calm", "joy", "care", "play", "think", "tired", "scared", "how", "intervene", "negligent", "creepy" };
                    if (!moods.Contains(item.Name, StringComparer.Ordinal) || !AssetPattern.IsMatch(value))
                        throw new InvalidDataException("Sprites must map a supported mood name to an assets/*.png or assets/*.jpg file.");
                }
                else if (feature == "themes")
                {
                    string[] colorKeys = { "accent", "background" };
                    string color = item.Value.ValueKind == JsonValueKind.String ? item.Value.GetString() ?? string.Empty : string.Empty;
                    if (!colorKeys.Contains(item.Name, StringComparer.Ordinal) ||
                        !Regex.IsMatch(color, "^#[0-9A-Fa-f]{6}([0-9A-Fa-f]{2})?$") )
                        throw new InvalidDataException("Themes only accept #RRGGBB or #AARRGGBB accent/background colors.");
                }
                else if (feature == "minigames")
                {
                    string definition = item.Value.ValueKind == JsonValueKind.String ? item.Value.GetString() ?? string.Empty : string.Empty;
                    string[] parts = definition.Split('|', 3, StringSplitOptions.TrimEntries);
                    if (!Regex.IsMatch(item.Name, "^[a-z0-9_-]{1,40}$") || parts.Length != 3 ||
                        parts.Any(part => string.IsNullOrWhiteSpace(part) || part.Length > 300))
                        throw new InvalidDataException("Mini-games must use id: 'title|question|answer' with short text values.");
                }
            }
        }

        private static void ValidateText(string? value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 2000)
                throw new InvalidDataException("A text entry must contain between 1 and 2000 characters.");
        }

        private static void ValidateSpriteReferences(string manifestJson, HashSet<string> archivePaths)
        {
            using JsonDocument document = JsonDocument.Parse(manifestJson);
            if (!document.RootElement.TryGetProperty("sprites", out JsonElement sprites)) return;

            foreach (JsonProperty sprite in sprites.EnumerateObject())
                if (!archivePaths.Any(path => string.Equals(path, sprite.Value.GetString(), StringComparison.Ordinal)))
                    throw new InvalidDataException($"Sprite asset not found: {sprite.Value.GetString()}.");
        }

        private static string[] GetFeatures(JsonElement root)
            => root.EnumerateObject().Select(p => p.Name).Where(AllowedFeatures.Contains).ToArray();

        private static string RequiredString(JsonElement root, string property, int maxLength)
        {
            if (!root.TryGetProperty(property, out JsonElement value) || value.ValueKind != JsonValueKind.String)
                throw new InvalidDataException($"The manifest is missing '{property}'.");
            string result = value.GetString()?.Trim() ?? string.Empty;
            if (result.Length == 0 || result.Length > maxLength)
                throw new InvalidDataException($"Invalid manifest value for '{property}'.");
            return result;
        }

        private static async Task CopyBoundedAsync(Stream source, string destination, long limit)
        {
            byte[] buffer = new byte[81920];
            long total = 0;
            await using var target = File.Create(destination);
            int read;
            while ((read = await source.ReadAsync(buffer)) > 0)
            {
                total += read;
                if (total > limit) throw new InvalidDataException("The mod package is larger than 20 MB.");
                await target.WriteAsync(buffer.AsMemory(0, read));
            }
        }

        private sealed record CachedMod(InstalledMod Info, JsonElement Manifest, string Directory);
        private sealed record ModManifest(string Id, string Name, string Version, string[] Features, string Json);
    }
}
