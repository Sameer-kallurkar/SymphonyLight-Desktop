using System;

namespace SymphonyLight.App
{
    public static class ModeNames
    {
        public static readonly string[] Names = new string[117]
        {
            "Automatic loop", "Red gradient", "Green gradient", "Blue gradient",
            "Yellow gradient", "Cyan gradient", "Purple gradient", "White gradient",
            "7 colors gradient", "7 colors gradient (alt)", "Alternate red-yellow gradient",
            "Alternate red-purple gradient", "Alternate green-cyan gradient",
            "Alternate green-purple gradient", "Alternate blue-yellow gradient",
            "Alternate blue-purple gradient", "Red horse racing", "Green horse racing",
            "Blue horse racing", "Yellow horse racing", "Cyan horse racing",
            "Purple horse racing", "White horse racing", "7 colors horse racing",
            "Red breathing", "Green breathing", "Blue breathing", "Yellow breathing",
            "Cyan breathing", "Purple breathing", "White breathing", "7 colors breathing",
            "Red blink", "Green blink", "Blue blink", "Yellow blink", "Cyan blink",
            "Purple blink", "White blink", "7 colors blink", "Red fade", "Green fade",
            "Blue fade", "Yellow fade", "Cyan fade", "Purple fade", "White fade",
            "7 colors fade", "Red strobe", "Green strobe", "Blue strobe", "Yellow strobe",
            "Cyan strobe", "Purple strobe", "White strobe", "7 colors strobe",
            "Red pulse", "Green pulse", "Blue pulse", "Yellow pulse", "Cyan pulse",
            "Purple pulse", "White pulse", "7 colors pulse", "Red running", "Green running",
            "Blue running", "Yellow running", "Cyan running", "Purple running",
            "White running", "7 colors running", "Red chasing", "Green chasing",
            "Blue chasing", "Yellow chasing", "Cyan chasing", "Purple chasing",
            "White chasing", "7 colors chasing", "Red water", "Green water", "Blue water",
            "Yellow water", "Cyan water", "Purple water", "White water", "7 colors water",
            "Red tail", "Green tail", "Blue tail", "Yellow tail", "Cyan tail",
            "Purple tail", "White tail", "7 colors tail", "Red flow", "Green flow",
            "Blue flow", "Yellow flow", "Cyan flow", "Purple flow", "White flow",
            "7 colors flow", "Red wave", "Green wave", "Blue wave", "Yellow wave",
            "Cyan wave", "Purple wave", "White wave", "7 colors wave", "Red dots",
            "Green dots", "Blue dots", "White dots on purple", "Yellow dots on white"
        };

        public static readonly string[] TabLabels = new[]
        {
            "Basic", "Opening & closing", "Transition", "Running water", "Flow", "Tailing", "Running"
        };

        public static readonly (int start, int end)[] TabRanges = new[]
        {
            (1, 34), (35, 44), (45, 54), (55, 63), (64, 75), (76, 83), (84, 117)
        };

        public static int GetTabForMode(int modeIndex1Based)
        {
            for (int i = 0; i < TabRanges.Length; i++)
            {
                if (modeIndex1Based >= TabRanges[i].start && modeIndex1Based <= TabRanges[i].end)
                    return i;
            }
            return 0;
        }
    }
}