using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Domain.Time;

namespace ScheduleApp.ApplicationCore.Attendance;

/// <summary>Which punch one is: a clock's and a manual entry are numbered apart, so its Id alone doesn't say.</summary>
public readonly record struct PunchKey(int PunchId, bool IsManual)
{
    public static PunchKey Of(AttendanceLog punch) => new(punch.Id, punch.Source == AttendanceLogSource.Manual);

    public static PunchKey Of(DayPunchPairingSlot slot) => new(slot.PunchId, slot.IsManualPunch);
}

/// <summary>A stretch of a flexible day's work: its clock-in and its clock-out.</summary>
public sealed record FlexiblePair(AttendanceLog In, AttendanceLog Out);

/// <summary>Where a punch is in the pairing's editor: which row, from 0, and which side of it.</summary>
public sealed record PunchPlacement(AttendanceLog Punch, int SegmentIndex, PairingRole Role);

/// <summary>A flexible day's punches paired, and those with no pair, any of which leaves the day Partial.</summary>
public sealed record FlexiblePairing(IReadOnlyList<FlexiblePair> Pairs, IReadOnlyList<AttendanceLog> Unpaired)
{
    public static readonly FlexiblePairing Empty = new([], []);

    public bool HasUnpairedPunch => Unpaired.Count > 0;
}

/// <summary>Which punch of a flexible day goes with which: by their time, or as someone set them by hand.</summary>
public static class FlexiblePairingBuilder
{
    /// <summary>
    /// The first in, the second out, and so on; the last of an odd count has no pair. Two stretches with less than
    /// <paramref name="minimumBreakGapHours"/> between them are one: that's no break.
    /// </summary>
    /// <param name="orderedPunches">In time order, with the second taps out (<see cref="FlexibleDayPunches.Normalize"/>).</param>
    public static FlexiblePairing BuildDefault(IReadOnlyList<AttendanceLog> orderedPunches, decimal minimumBreakGapHours)
    {
        List<FlexiblePair> pairs = [];
        for (var i = 0; i + 1 < orderedPunches.Count; i += 2)
        {
            var (clockIn, clockOut) = (orderedPunches[i], orderedPunches[i + 1]);
            if (pairs.Count > 0 && Hours.Of(clockIn.Timestamp - pairs[^1].Out.Timestamp) < minimumBreakGapHours)
            {
                pairs[^1] = pairs[^1] with { Out = clockOut };
            }
            else
            {
                pairs.Add(new(clockIn, clockOut));
            }
        }

        return new(pairs, orderedPunches.Count % 2 == 0 ? [] : [orderedPunches[^1]]);
    }

    /// <summary>
    /// Each row's punches paired in time order, as they were placed by hand (<see cref="PlaceFromOverride"/>): a second in
    /// before an out leaves the first with no pair, and so is an out with no in. A pair that starts before an earlier one has
    /// ended is taken apart, as the time they share would be counted twice.
    /// </summary>
    public static FlexiblePairing BuildFromOverride(
        IReadOnlyList<AttendanceLog> orderedPunches, IReadOnlyDictionary<PunchKey, (int Segment, PairingRole Role)> places)
    {
        List<FlexiblePair> pairs = [];
        List<AttendanceLog> unpaired = [];
        foreach (var row in PlaceFromOverride(orderedPunches, places).GroupBy(p => p.SegmentIndex).OrderBy(g => g.Key))
        {
            AttendanceLog? open = null;
            foreach (var (punch, _, role) in row)
            {
                if (role == PairingRole.Out && open is not null)
                {
                    pairs.Add(new(open, punch));
                    open = null;
                }
                else if (role == PairingRole.Out)
                {
                    unpaired.Add(punch);
                }
                else
                {
                    AddTo(unpaired, open);
                    open = punch;
                }
            }

            AddTo(unpaired, open);
        }

        List<FlexiblePair> kept = [];
        foreach (var pair in pairs.OrderBy(p => p.In.Timestamp))
        {
            if (kept.Count > 0 && pair.In.Timestamp < kept[^1].Out.Timestamp)
            {
                unpaired.AddRange([pair.In, pair.Out]);
            }
            else
            {
                kept.Add(pair);
            }
        }

        return new(kept, unpaired);

        static void AddTo(List<AttendanceLog> list, AttendanceLog? punch)
        {
            if (punch is not null)
            {
                list.Add(punch);
            }
        }
    }

    /// <summary>
    /// Which row and side each punch has. One that came after the pairing was saved isn't in it, and goes in the row of the
    /// punch before it, on the other side; the first of a day, in the first row as an in.
    /// </summary>
    public static IReadOnlyList<PunchPlacement> PlaceFromOverride(
        IReadOnlyList<AttendanceLog> orderedPunches, IReadOnlyDictionary<PunchKey, (int Segment, PairingRole Role)> places)
    {
        List<PunchPlacement> placed = new(orderedPunches.Count);
        foreach (var punch in orderedPunches)
        {
            placed.Add(places.TryGetValue(PunchKey.Of(punch), out var place) ? new(punch, place.Segment, place.Role)
                : placed.Count == 0 ? new(punch, 0, PairingRole.In)
                : new(punch, placed[^1].SegmentIndex, placed[^1].Role == PairingRole.In ? PairingRole.Out : PairingRole.In));
        }

        return placed;
    }

    /// <summary>A saved pairing's places by punch.</summary>
    public static IReadOnlyDictionary<PunchKey, (int Segment, PairingRole Role)> PlacesIn(DayPunchPairing pairing) =>
        pairing.Slots.GroupBy(PunchKey.Of).ToDictionary(g => g.Key, g => (g.Last().SegmentIndex, g.Last().Role));
}
