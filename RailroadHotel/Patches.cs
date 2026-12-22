using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Game;
using HarmonyLib;
using Model;
using Model.Ops;

namespace RailroadHotel
{
    /// <summary>
    /// How long passengers last. The game drops a rider or a waiting transfer 4 game hours after they first boarded
    /// (<c>PassengerExpiration.Tick</c>: <c>TimeWeather.Now.AddingHours(-4f)</c>); a group waiting at the stop it
    /// started from never expires (<c>PassengerStop.ExpirePassengers</c> skips <c>Origin == identifier</c>). In timetable
    /// mode a stop offers only destinations reached within 4 hours of departure
    /// (<c>PassengerStopTimetableLogic.GetTimetableDestinations</c>). A map's <c>travelHours</c> replaces both 4s.
    /// </summary>
    internal static class TravelTime
    {
        public static float Hours() => HotelConfig.TravelHours;
        public static float NegHours() => -HotelConfig.TravelHours;

        /// <summary>Replaces the one <c>ldc.r4 <paramref name="value"/></c> with a call to <paramref name="with"/>.</summary>
        internal static IEnumerable<CodeInstruction> Swap(IEnumerable<CodeInstruction> instructions, float value,
                                                          string with, string where)
        {
            int n = 0;
            MethodInfo call = AccessTools.Method(typeof(TravelTime), with);
            foreach (CodeInstruction ci in instructions)
            {
                if (ci.opcode == OpCodes.Ldc_R4 && ci.operand is float f && f == value)
                {
                    n++;
                    yield return new CodeInstruction(OpCodes.Call, call).MoveLabelsFrom(ci).MoveBlocksFrom(ci);
                    continue;
                }
                yield return ci;
            }
            if (n != 1) Loader.LogError($"Expected one {value}f in {where}, replaced {n}: the game may have changed");
        }

        [HarmonyPatch(typeof(PassengerExpiration), "Tick")]
        internal static class TickPatch
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
                => Swap(instructions, -MapHotels.GameHours, nameof(NegHours), "PassengerExpiration.Tick");
        }

        [HarmonyPatch(typeof(PassengerStopTimetableLogic), nameof(PassengerStopTimetableLogic.GetTimetableDestinations))]
        internal static class TimetablePatch
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
                => Swap(instructions, MapHotels.GameHours, nameof(Hours), "PassengerStopTimetableLogic.GetTimetableDestinations");
        }
    }

    /// <summary>
    /// The hotel. A passenger who leaves a train at a stop that isn't theirs waits there as a transfer, keeping the time
    /// they first boarded (<c>PassengerStop.UnloadOne</c> → <c>OffsetWaiting(destination, origin, boarded, +1)</c>).
    /// At a hotel they check in: the clock starts again, and while they wait there they last <c>stayHours</c> instead
    /// of <c>travelHours</c>, so they can sleep over and take the next day's train.
    /// </summary>
    internal static class Hotel
    {
        /// <summary>Check-in: a transfer arriving by train (+1, from another stop) starts its clock now.</summary>
        [HarmonyPatch(typeof(PassengerStop), "OffsetWaiting")]
        internal static class CheckInPatch
        {
            private static void Prefix(PassengerStop __instance, string origin, ref GameDateTime sourceGroupBoarded, int delta)
            {
                if (delta <= 0 || origin == __instance.identifier) return;
                MapHotels map = HotelConfig.Current;
                if (map == null || !map.IsHotel(__instance.identifier)) return;
                sourceGroupBoarded = TimeWeather.Now;
            }
        }

        /// <summary>The stay: at a hotel, waiting transfers expire after stayHours (never sooner than travelHours).</summary>
        [HarmonyPatch(typeof(PassengerStop), nameof(PassengerStop.ExpirePassengers))]
        internal static class StayPatch
        {
            private static void Prefix(PassengerStop __instance, ref GameDateTime expiration)
            {
                MapHotels map = HotelConfig.Current;
                if (map == null || !map.IsHotel(__instance.identifier)) return;
                float hours = System.Math.Max(map.StayHours, map.TravelHours);
                expiration = TimeWeather.Now.AddingHours(-hours);
            }
        }
    }

    /// <summary>
    /// The meal stop. Riders staying aboard through a hotel stop get <c>mealStopShare</c> of travelHours back, once per
    /// call there, never past a fresh ticket (boarded now). Applied when the stop first works the car
    /// (<c>PassengerStop.LoadUnloadCar</c>); a car is not topped up at the same stop again within <see cref="Revisit"/>.
    /// </summary>
    internal static class MealStop
    {
        internal const float Revisit = 2f; // game hours

        private static readonly Dictionary<string, (string stop, double at)> LastMeal = new Dictionary<string, (string, double)>();

        [HarmonyPatch(typeof(PassengerStop), "LoadUnloadCar")]
        internal static class ServePatch
        {
            private static void Prefix(PassengerStop __instance, Car car)
            {
                if (car == null) return;
                MapHotels map = HotelConfig.Current;
                if (map == null || map.MealStopShare <= 0f || !map.IsHotel(__instance.identifier)) return;
                PassengerMarker? maybe = car.GetPassengerMarker();
                if (!maybe.HasValue) return;
                PassengerMarker marker = maybe.Value;
                if (marker.Groups == null || marker.Groups.Count == 0) return;

                GameDateTime now = TimeWeather.Now;
                if (LastMeal.TryGetValue(car.id, out var last) && last.stop == __instance.identifier &&
                    now.TotalSeconds - last.at < Revisit * 3600.0) return;
                LastMeal[car.id] = (__instance.identifier, now.TotalSeconds);

                double give = map.MealStopShare * map.TravelHours * 3600.0;
                int served = 0;
                for (int i = 0; i < marker.Groups.Count; i++)
                {
                    PassengerGroup g = marker.Groups[i];
                    if (g.Destination == __instance.identifier) continue;
                    double boarded = System.Math.Min(now.TotalSeconds, g.Boarded.TotalSeconds + give);
                    if (boarded <= g.Boarded.TotalSeconds) continue;
                    g.Boarded = new GameDateTime(boarded);
                    marker.Groups[i] = g;
                    served += g.Count;
                }
                if (served == 0) return;
                car.SetPassengerMarker(marker);
                Loader.Log($"Meal stop at {__instance.identifier}: {served} rider(s) on {car.DisplayName} topped up");
            }
        }
    }
}
