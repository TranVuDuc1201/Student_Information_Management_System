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

        private static readonly Regex TimeRangeRegex = new(
            @"(?<start>\d{1,2}:\d{2}(?:\s*[AaPp][Mm])?)\s*(?:-|–|—|to)\s*(?<end>\d{1,2}:\d{2}(?:\s*[AaPp][Mm])?)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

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
            var matchedDays = new List<DayOfWeek>();

            foreach (var (pattern, day) in DayPatterns)
            {
                if (Regex.IsMatch(input, pattern, RegexOptions.IgnoreCase) && !matchedDays.Contains(day))
                {
                    matchedDays.Add(day);
                }
            }

            if (matchedDays.Count == 0)
            {
                return new ParsedScheduleResult { IsParsed = false };
            }

            var timeMatch = TimeRangeRegex.Match(input);
            if (!timeMatch.Success)
            {
                return new ParsedScheduleResult { IsParsed = false };
            }

            if (!TryParseTime(timeMatch.Groups["start"].Value, out var startTime) ||
                !TryParseTime(timeMatch.Groups["end"].Value, out var endTime) ||
                endTime <= startTime)
            {
                return new ParsedScheduleResult { IsParsed = false };
            }

            var formattedRange = $"{startTime:hh\\:mm} - {endTime:hh\\:mm}";
            var durationHours = Math.Round((endTime - startTime).TotalHours, 2);

            var slots = matchedDays
                .OrderBy(d => Array.IndexOf(AcademicDays, d))
                .Select(day => new ParsedScheduleSlot
                {
                    DayOfWeek = day,
                    DayShortName = GetDayShortName(day),
                    DayFullName = GetDayFullName(day),
                    StartTime = startTime,
                    EndTime = endTime,
                    TimeRange = formattedRange,
                    DurationHours = durationHours
                })
                .ToList();

            return new ParsedScheduleResult
            {
                IsParsed = true,
                Slots = slots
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
