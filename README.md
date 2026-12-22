# Railroad Hotel

A small Railroader mod for map makers whose passenger trips are long. It does nothing on a map that doesn't ask for it.

In the base game a passenger lasts 4 game hours from boarding: on the train, or waiting at a station on the way to change trains. (Passengers waiting at their own home station never expire.) On a big map a through train can take longer than that, and passengers who change trains overnight are lost.

## What a map can set

Put a `railroad-hotel.json` in your map's mod pack folder (beside its `Info.json`):

```json
{
  "maps": {
    "your-name/your-map": {
      "travelHours": 8,
      "hotels": ["myton"],
      "stayHours": 24,
      "mealStopShare": 0.5
    }
  }
}
```

- **`travelHours`**: how long riders and changing passengers last, instead of the game's 4. Timetable mode offers destinations this far ahead too.
- **`hotels`**: passenger stop identifiers (the keys under `ops/stations` in your Map.json) that have a railroad hotel.
- **`stayHours`** (default 24): a passenger who gets off at a hotel to change trains checks in. Their clock starts again, and they wait there this long instead of `travelHours`, so they can sleep over and take the next day's train.
- **`mealStopShare`** (default 0.5): passengers who stay aboard through a hotel stop get this share of `travelHours` back, once per call, never more than a fresh ticket.

The key under `maps` is the map's identifier (usually its pack identifier). Every setting but that is optional. Add `dibujaron/railroad-hotel` to your pack's required dependencies.

The hotel building itself is up to the map: the mod only changes how the passengers behave.

## Building

Copy `Paths.user.example` to `Paths.user` and set your game folder and where to put the built mod, then `dotnet build -c Release`. The mod ships its own `0Harmony.dll` (the game has none).

MIT licensed.
