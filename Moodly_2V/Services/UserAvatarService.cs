using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Storage;

namespace Moodly_2V.Services
{
    public static class UserAvatarService
    {
        private const long MaxAvatarBytes = 5 * 1024 * 1024;
        private static readonly string AvatarDirectory = Path.Combine(FileSystem.AppDataDirectory, "Profile");
        private static readonly string PngPath = Path.Combine(AvatarDirectory, "avatar.png");
        private static readonly string JpegPath = Path.Combine(AvatarDirectory, "avatar.jpg");

        public static string? AvatarPath
        {
            get
            {
                if (File.Exists(PngPath)) return PngPath;
                if (File.Exists(JpegPath)) return JpegPath;
                return null;
            }
        }

        public static ImageSource? CreateImageSource()
        {
            string? path = AvatarPath;
            return path == null ? null : ImageSource.FromStream(() => File.OpenRead(path));
        }

        public static async Task SetAvatarAsync(FileResult image)
        {
            ArgumentNullException.ThrowIfNull(image);
            Directory.CreateDirectory(AvatarDirectory);
            string temporaryPath = Path.Combine(AvatarDirectory, "avatar.tmp");

            try
            {
                await using (Stream source = await image.OpenReadAsync())
                await using (var destination = File.Create(temporaryPath))
                {
                    byte[] buffer = new byte[81920];
                    long total = 0;
                    int read;
                    while ((read = await source.ReadAsync(buffer)) > 0)
                    {
                        total += read;
                        if (total > MaxAvatarBytes)
                            throw new InvalidDataException("The selected image is larger than 5 MB.");
                        await destination.WriteAsync(buffer.AsMemory(0, read));
                    }
                }

                string extension = await DetectImageExtensionAsync(temporaryPath);
                string targetPath = extension == ".png" ? PngPath : JpegPath;
                string otherPath = extension == ".png" ? JpegPath : PngPath;
                File.Move(temporaryPath, targetPath, overwrite: true);
                if (File.Exists(otherPath)) File.Delete(otherPath);
            }
            finally
            {
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            }
        }

        public static void ClearAvatar()
        {
            if (File.Exists(PngPath)) File.Delete(PngPath);
            if (File.Exists(JpegPath)) File.Delete(JpegPath);
        }

        private static async Task<string> DetectImageExtensionAsync(string path)
        {
            byte[] header = new byte[8];
            await using var stream = File.OpenRead(path);
            int read = await stream.ReadAsync(header);

            if (read == 8 && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E &&
                header[3] == 0x47 && header[4] == 0x0D && header[5] == 0x0A &&
                header[6] == 0x1A && header[7] == 0x0A)
                return ".png";

            if (read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
                return ".jpg";

            throw new InvalidDataException("Select a valid PNG or JPEG image.");
        }
    }
}
