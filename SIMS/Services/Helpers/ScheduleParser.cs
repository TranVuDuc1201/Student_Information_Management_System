using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace SIMS.Services.Helpers
{
    public sealed class ParsedScheduleSlot
    {
        public DayOfWeek DayOfWeek { get; init; }
        public string DayShortName { get; init; } = string.Empty;
        public string DayFullName { get; init; } = string.Empty;
        public TimeSpan StartTime { get; init; }
        public TimeSpan EndTime { get; init; }
        public string TimeRange { get; init; } = string.Empty;
        public double DurationHours { get; init; }
    }

    public sealed class ParsedScheduleResult
    {
        public bool IsParsed { get; init; }
        public List<ParsedScheduleSlot> Slots { get; init; } = new();
    }

    public static partial class ScheduleParser
    {
        private static readonly (string Pattern, DayOfWeek Day)[] DayPatterns =
        {
            (@"\b(?:mon(?:day)?)\b", DayOfWeek.Monday),
            (@"\b(?:tue(?:s(?:day)?)?)\b", DayOfWeek.Tuesday),
            (@"\b(?:wed(?:nesday)?)\b", DayOfWeek.Wednesday),
            (@"\b(?:thu(?:r(?:s(?:day)?)?)?)\b", DayOfWeek.Thursday),
            (@"\b(?:fri(?:day)?)\b", DayOfWeek.Friday),
            (@"\b(?:sat(?:urday)?)\b", DayOfWeek.Saturday),
            (@"\b(?:sun(?:day)?)\b", DayOfWeek.Sunday)
        };

        private static readonly Regex DayRangeRegex = new(
            @"(?<startDay>\b(?:mon(?:day)?|tue(?:s(?:day)?)?|wed(?:nesday)?|thu(?:r(?:s(?:day)?)?)?|fri(?:day)?|sat(?:urday)?|sun(?:day)?)\b)\s*(?:-|–|—|to)\s*(?<endDay>\b(?:mon(?:day)?|tue(?:s(?:day)?)?|wed(?:nesday)?|thu(?:r(?:s(?:day)?)?)?|fri(?:day)?|sat(?:urday)?|sun(?:day)?)\b)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex TimeRangeRegex = new(
            @"(?<start>\d{1,2}:\d{2}(?:\s*[AaPp][Mm])?)\s*(?:-|–|—|to)\s*(?<end>\d{1,2}:\d{2}(?:\s*[AaPp][Mm])?)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex MeridiemRegex = new(
            @"(?<meridiem>[AaPp][Mm])\s*$",
            RegexOptions.Compiled);

        private static readonly Regex HourMinuteRegex = new(
            @"^(?<hour>\d{1,2}):(?<minute>\d{2})$",
            RegexOptions.Compiled);

        public static readonly DayOfWeek[] AcademicDays =
        {
            DayOfWeek.Monday,
            DayOfWeek.Tuesday,
            DayOfWeek.Wednesday,
            DayOfWeek.Thursday,
            DayOfWeek.Friday,
            DayOfWeek.Saturday,
            DayOfWeek.Sunday
        };

        public static ParsedScheduleResult Parse(string? rawScheduleTime)
        {
            if (string.IsNullOrWhiteSpace(rawScheduleTime))
            {
                return new ParsedScheduleResult { IsParsed = false };
            }

            var input = rawScheduleTime.Trim();
            var timeMatches = TimeRangeRegex.Matches(input);
            if (timeMatches.Count == 0)
            {
                return new ParsedScheduleResult { IsParsed = false };
            }

            var parsedSlots = new List<ParsedScheduleSlot>();
            var seenSlotKeys = new HashSet<(DayOfWeek Day, TimeSpan Start, TimeSpan End)>();

            if (timeMatches.Count == 1)
            {
                var timeMatch = timeMatches[0];
                var daySegment = input.Remove(timeMatch.Index, timeMatch.Length);

                if (!TryExtractDays(daySegment, out var matchedDays) || matchedDays.Count == 0)
                {
                    return new ParsedScheduleResult { IsParsed = false };
                }

                if (!TryParseTimeRange(
                        timeMatch.Groups["start"].Value,
                        timeMatch.Groups["end"].Value,
                        out var startTime,
                        out var endTime))
                {
                    return new ParsedScheduleResult { IsParsed = false };
                }

                AddSlotsForDays(matchedDays, startTime, endTime, parsedSlots, seenSlotKeys);
            }
            else
            {
                // Multi-slot schedule: e.g., "Mon (09:00 - 11:00), Wed (13:00 - 15:00)"
                // Each time range must be preceded by its own valid day specification,
                // and no trailing day tokens may appear after the final time range.
                var lastMatch = timeMatches[timeMatches.Count - 1];
                var trailingText = input.Substring(lastMatch.Index + lastMatch.Length);
                if (ContainsAnyDayToken(trailingText))
                {
                    return new ParsedScheduleResult { IsParsed = false };
                }

                for (int i = 0; i < timeMatches.Count; i++)
                {
                    var currentMatch = timeMatches[i];
                    int segmentStart = i == 0
                        ? 0
                        : timeMatches[i - 1].Index + timeMatches[i - 1].Length;
                    var daySegment = input.Substring(segmentStart, currentMatch.Index - segmentStart);

                    if (!TryExtractDays(daySegment, out var segmentDays) || segmentDays.Count == 0)
                    {
                        return new ParsedScheduleResult { IsParsed = false };
                    }

                    if (!TryParseTimeRange(
                            currentMatch.Groups["start"].Value,
                            currentMatch.Groups["end"].Value,
                            out var startTime,
                            out var endTime))
                    {
                        return new ParsedScheduleResult { IsParsed = false };
                    }

                    AddSlotsForDays(segmentDays, startTime, endTime, parsedSlots, seenSlotKeys);
                }
            }

            if (parsedSlots.Count == 0)
            {
                return new ParsedScheduleResult { IsParsed = false };
            }

            var orderedSlots = parsedSlots
                .OrderBy(s => Array.IndexOf(AcademicDays, s.DayOfWeek))
                .ThenBy(s => s.StartTime)
                .ThenBy(s => s.EndTime)
                .ToList();

            return new ParsedScheduleResult
            {
                IsParsed = true,
                Slots = orderedSlots
            };
        }

        public static bool HasOverlap(string? scheduleA, string? scheduleB)
        {
            var parsedA = Parse(scheduleA);
            var parsedB = Parse(scheduleB);
            if (!parsedA.IsParsed || !parsedB.IsParsed)
            {
                return false;
            }

            foreach (var slotA in parsedA.Slots)
            {
                foreach (var slotB in parsedB.Slots)
                {
                    if (slotA.DayOfWeek == slotB.DayOfWeek &&
                        slotA.StartTime < slotB.EndTime &&
                        slotB.StartTime < slotA.EndTime)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public static string GetDayShortName(DayOfWeek day) => day switch
        {
            DayOfWeek.Monday => "Mon",
            DayOfWeek.Tuesday => "Tue",
            DayOfWeek.Wednesday => "Wed",
            DayOfWeek.Thursday => "Thu",
            DayOfWeek.Friday => "Fri",
            DayOfWeek.Saturday => "Sat",
            DayOfWeek.Sunday => "Sun",
            _ => day.ToString()[..3]
        };

        public static string GetDayFullName(DayOfWeek day) => day.ToString();

        public static string GetIcsByDayCode(DayOfWeek day) => day switch
        {
            DayOfWeek.Monday => "MO",
            DayOfWeek.Tuesday => "TU",
            DayOfWeek.Wednesday => "WE",
            DayOfWeek.Thursday => "TH",
            DayOfWeek.Friday => "FR",
            DayOfWeek.Saturday => "SA",
            DayOfWeek.Sunday => "SU",
            _ => "MO"
        };

        private static void AddSlotsForDays(
            IEnumerable<DayOfWeek> days,
            TimeSpan startTime,
            TimeSpan endTime,
            List<ParsedScheduleSlot> target,
            HashSet<(DayOfWeek Day, TimeSpan Start, TimeSpan End)> seenSlotKeys)
        {
            var formattedRange = $"{startTime:hh\\:mm} - {endTime:hh\\:mm}";
            var durationHours = Math.Round((endTime - startTime).TotalHours, 2);

            foreach (var day in days)
            {
                if (!seenSlotKeys.Add((day, startTime, endTime)))
                {
                    continue;
                }

                target.Add(new ParsedScheduleSlot
                {
                    DayOfWeek = day,
                    DayShortName = GetDayShortName(day),
                    DayFullName = GetDayFullName(day),
                    StartTime = startTime,
                    EndTime = endTime,
                    TimeRange = formattedRange,
                    DurationHours = durationHours
                });
            }
        }

        private static bool ContainsAnyDayToken(string segment)
        {
            if (string.IsNullOrWhiteSpace(segment))
            {
                return false;
            }

            foreach (var (pattern, _) in DayPatterns)
            {
                if (Regex.IsMatch(segment, pattern, RegexOptions.IgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryExtractDays(string segment, out List<DayOfWeek> matchedDays)
        {
            matchedDays = new List<DayOfWeek>();
            if (string.IsNullOrWhiteSpace(segment))
            {
                return false;
            }

            // Expand explicit day ranges such as "Mon-Fri" or "Monday to Wednesday"
            foreach (Match rangeMatch in DayRangeRegex.Matches(segment))
            {
                if (!TryResolveDayToken(rangeMatch.Groups["startDay"].Value, out var startDay) ||
                    !TryResolveDayToken(rangeMatch.Groups["endDay"].Value, out var endDay))
                {
                    return false;
                }

                int startIdx = Array.IndexOf(AcademicDays, startDay);
                int endIdx = Array.IndexOf(AcademicDays, endDay);
                if (startIdx < 0 || endIdx < 0 || startIdx > endIdx)
                {
                    return false;
                }

                for (int idx = startIdx; idx <= endIdx; idx++)
                {
                    var expandedDay = AcademicDays[idx];
                    if (!matchedDays.Contains(expandedDay))
                    {
                        matchedDays.Add(expandedDay);
                    }
                }
            }

            foreach (var (pattern, day) in DayPatterns)
            {
                if (Regex.IsMatch(segment, pattern, RegexOptions.IgnoreCase) && !matchedDays.Contains(day))
                {
                    matchedDays.Add(day);
                }
            }

            return matchedDays.Count > 0;
        }

        private static bool TryResolveDayToken(string token, out DayOfWeek day)
        {
            foreach (var (pattern, candidate) in DayPatterns)
            {
                if (Regex.IsMatch(token, pattern, RegexOptions.IgnoreCase))
                {
                    day = candidate;
                    return true;
                }
            }

            day = default;
            return false;
        }

        private static bool TryParseTimeRange(string startRaw, string endRaw, out TimeSpan startTime, out TimeSpan endTime)
        {
            startTime = default;
            endTime = default;

            var startTrimmed = startRaw.Trim();
            var endTrimmed = endRaw.Trim();

            var startMeridiemMatch = MeridiemRegex.Match(startTrimmed);
            var endMeridiemMatch = MeridiemRegex.Match(endTrimmed);

            if (!startMeridiemMatch.Success && endMeridiemMatch.Success)
            {
                if (!TryParseTime(endTrimmed, out endTime))
                {
                    return false;
                }

                var hmMatch = HourMinuteRegex.Match(startTrimmed);
                if (!hmMatch.Success || !int.TryParse(hmMatch.Groups["hour"].Value, out int startHour))
                {
                    return false;
                }

                if (startHour > 12)
                {
                    return TryParseTime(startTrimmed, out startTime) && endTime > startTime;
                }

                var endMeridiem = endMeridiemMatch.Groups["meridiem"].Value.ToUpperInvariant();
                if (TryParseTime($"{startTrimmed} {endMeridiem}", out var inheritedStart) && inheritedStart < endTime)
                {
                    startTime = inheritedStart;
                    return true;
                }

                if (endMeridiem == "PM" && startHour >= 7 && startHour <= 11 &&
                    TryParseTime($"{startTrimmed} AM", out var morningStart) && morningStart < endTime)
                {
                    startTime = morningStart;
                    return true;
                }

                return false;
            }

            if (startMeridiemMatch.Success && !endMeridiemMatch.Success)
            {
                if (!TryParseTime(startTrimmed, out startTime))
                {
                    return false;
                }

                var hmMatch = HourMinuteRegex.Match(endTrimmed);
                if (!hmMatch.Success || !int.TryParse(hmMatch.Groups["hour"].Value, out int endHour))
                {
                    return false;
                }

                if (endHour > 12)
                {
                    return TryParseTime(endTrimmed, out endTime) && endTime > startTime;
                }

                var startMeridiem = startMeridiemMatch.Groups["meridiem"].Value.ToUpperInvariant();
                if (TryParseTime($"{endTrimmed} {startMeridiem}", out var inheritedEnd) && inheritedEnd > startTime)
                {
                    endTime = inheritedEnd;
                    return true;
                }

                if (startMeridiem == "AM" && endHour >= 1 && endHour <= 5 &&
                    TryParseTime($"{endTrimmed} PM", out var afternoonEnd) && afternoonEnd > startTime)
                {
                    endTime = afternoonEnd;
                    return true;
                }

                return false;
            }

            return TryParseTime(startTrimmed, out startTime) &&
                   TryParseTime(endTrimmed, out endTime) &&
                   endTime > startTime;
        }

        private static bool TryParseTime(string raw, out TimeSpan result)
        {
            var trimmed = raw.Trim();

            string[] formats =
            {
                "H:mm",
                "HH:mm",
                "h:mm tt",
                "hh:mm tt",
                "h:mmtt",
                "hh:mmtt"
            };

            if (DateTime.TryParseExact(trimmed, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            {
                result = dt.TimeOfDay;
                return true;
            }

            result = default;
            return false;
        }
    }
}
