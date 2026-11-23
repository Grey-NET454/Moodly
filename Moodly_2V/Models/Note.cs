using System;
using System.IO;
using System.Text.Json.Serialization;

namespace Moodly_2V.Models
{
    public class Note
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;

        [JsonIgnore]
        public string DateDisplay => Timestamp.ToLocalTime().ToString("dd.MM.yyyy HH:mm");

        [JsonIgnore]
        public string DateSection => Timestamp.ToLocalTime().ToString("dd.MM.yyyy");

        [JsonIgnore]
        public bool HasPhoto => !string.IsNullOrEmpty(PhotoPath) && File.Exists(PhotoPath);

        public string Mood { get; set; } = "";
        public string Text { get; set; } = "";
        public string PhotoPath { get; set; } = "";
    }
}
