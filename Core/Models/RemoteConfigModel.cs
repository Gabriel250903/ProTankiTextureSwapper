using System.Text.Json.Serialization;

namespace TextureSwapper.Core.Models
{
    public class MapAmbientTrackOption
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("url")]
        public string Url { get; set; } = string.Empty;
    }

    public class RemoteConfigModel
    {
        [JsonPropertyName("seasonal_enabled")]
        public bool SeasonalEnabled { get; set; } = false;

        [JsonPropertyName("halloween_enabled")]
        public bool HalloweenEnabled { get; set; } = false;

        [JsonPropertyName("thematic_gold_enabled")]
        public bool ThematicGoldEnabled { get; set; } = false;

        [JsonPropertyName("map_ambient_override_enabled")]
        public bool MapAmbientOverrideEnabled { get; set; } = false;

        [JsonPropertyName("map_ambient_tracks")]
        public List<MapAmbientTrackOption> MapAmbientTracks { get; set; } = [];
    }
}
