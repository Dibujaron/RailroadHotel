using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace RailroadHotel
{
    /// <summary>
    /// One map's passenger settings, from a <c>railroad-hotel.json</c> in any installed mod pack:
    /// <code>
    /// {
    ///   "maps": {
    ///     "author/map-pack": {
    ///       "travelHours": 8,          // how long riders and transfers last (the game's is 4)
    ///       "hotels": ["myton"],       // passenger stop identifiers with a railroad hotel
    ///       "stayHours": 24,           // how long a transfer may wait at a hotel
    ///       "mealStopShare": 0.5       // share of travelHours given back to riders at a hotel stop
    ///     }
    ///   }
    /// }
    /// </code>
    /// Every key but the map's is optional. A map with no entry keeps the game's rules.
    /// </summary>
    internal sealed class MapHotels
    {
        internal const float GameHours = 4f;

        internal float TravelHours = GameHours;
        internal float StayHours = 24f;
        internal float MealStopShare = 0.5f;
        internal readonly HashSet<string> Hotels = new HashSet<string>(StringComparer.Ordinal);
        internal string Source;

        internal bool IsHotel(string stop) => stop != null && Hotels.Contains(stop);
    }

    internal static class HotelConfig
    {
        internal const string FileName = "railroad-hotel.json";

        private static Dictionary<string, MapHotels> _maps;

        /// <summary>The active map's settings, or null for the game's rules.</summary>
        internal static MapHotels Current
        {
            get
            {
                string id;
                try { id = Game.ActiveMapDefinition.Identifier; }
                catch { return null; }
                if (string.IsNullOrEmpty(id)) return null;
                if (_maps == null) Load();
                return _maps.TryGetValue(id, out MapHotels m) ? m : null;
            }
        }

        internal static float TravelHours => Current?.TravelHours ?? MapHotels.GameHours;

        /// <summary>Reads every pack's file. The packs live side by side in the game's Mods and ModDev folders.</summary>
        internal static void Load()
        {
            _maps = new Dictionary<string, MapHotels>(StringComparer.Ordinal);
            foreach (string file in Files())
            {
                try
                {
                    JObject root = JObject.Parse(File.ReadAllText(file));
                    if (!(root["maps"] is JObject maps)) continue;
                    foreach (JProperty p in maps.Properties())
                    {
                        if (!(p.Value is JObject o)) continue;
                        var m = new MapHotels { Source = file };
                        m.TravelHours = (float?)o["travelHours"] ?? m.TravelHours;
                        m.StayHours = (float?)o["stayHours"] ?? m.StayHours;
                        m.MealStopShare = (float?)o["mealStopShare"] ?? m.MealStopShare;
                        if (o["hotels"] is JArray hotels)
                            foreach (JToken h in hotels) m.Hotels.Add((string)h);
                        _maps[p.Name] = m;
                        Loader.Log($"{p.Name}: passengers last {m.TravelHours} h, hotels at " +
                                   $"{(m.Hotels.Count == 0 ? "none" : string.Join(", ", m.Hotels))} " +
                                   $"(stay {m.StayHours} h, meal stop +{m.MealStopShare:P0}), from {file}");
                    }
                }
                catch (Exception ex)
                {
                    Loader.LogError($"Could not read {file}: {ex.Message}");
                }
            }
        }

        private static IEnumerable<string> Files()
        {
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string own = Loader.Context?.ModDirectory;
            if (!string.IsNullOrEmpty(own))
            {
                string parent = Path.GetDirectoryName(Path.GetFullPath(own).TrimEnd('\\', '/'));
                if (parent != null)
                {
                    roots.Add(parent);
                    string home = Path.GetDirectoryName(parent);
                    if (home != null)
                    {
                        roots.Add(Path.Combine(home, "Mods"));
                        roots.Add(Path.Combine(home, "ModDev"));
                    }
                }
            }
            foreach (string root in roots.Where(Directory.Exists))
            {
                string[] packs;
                try { packs = Directory.GetDirectories(root); }
                catch { continue; }
                foreach (string pack in packs)
                {
                    string file = Path.Combine(pack, FileName);
                    if (File.Exists(file)) yield return file;
                }
            }
        }
    }
}
