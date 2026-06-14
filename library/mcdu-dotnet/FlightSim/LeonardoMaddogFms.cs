// Copyright © 2026 onwards, Andrew Whewell
// All rights reserved.
//
// Redistribution and use of this software in source and binary forms, with or without modification, are permitted provided that the following conditions are met:
//    * Redistributions of source code must retain the above copyright notice, this list of conditions and the following disclaimer.
//    * Redistributions in binary form must reproduce the above copyright notice, this list of conditions and the following disclaimer in the documentation and/or other materials provided with the distribution.
//    * Neither the name of the author nor the names of the program's contributors may be used to endorse or promote products derived from this software without specific prior written permission.
//
// THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDERS AND CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

namespace McduDotNet.FlightSim
{
    /// <summary>
    /// Utility methods for the Leonardo Fly the Maddog FMS.
    /// </summary>
    public static class LeonardoMaddogFms
    {
        public const string CaptainClientDataName = "MaddogX CDU1 Data Atrb";

        public const string FirstOfficerClientDataName = "MaddogX CDU2 Data Atrb";

        public const int CaptainClientDataId = 85;

        public const int FirstOfficerClientDataId = 86;

        public const int CaptainClientDataDefinitionId = 802;

        public const int FirstOfficerClientDataDefinitionId = 801;

        public const int ClientDataTypeOffset = 0;

        public const int ClientDataDisplayOffset = 8;

        public const int ClientDataAttributesOffset = ClientDataDisplayOffset + Metrics.Cells;

        public const int ClientDataSize = ClientDataAttributesOffset + Metrics.Cells;

        public const string CaptainFmsEventVariable = "L:CM1_FMS_event";

        public const string FirstOfficerFmsEventVariable = "L:CM2_FMS_event";

        public const string CaptainExecAnnunciatorVariable = "L:CM1_FMS_exec_adv1";

        public const string FirstOfficerExecAnnunciatorVariable = "L:CM2_FMS_exec_adv1";

        public const int NativePressEventBase = 536870912;

        public const int NativeReleaseEventBase = 131072;

        private const byte _CduTypeHoneywell = 0;
        private const byte _ColourMask = 0x0f;
        private const byte _FlagSmallFont = 0x80;
        private const byte _FlagReverseVideo = 0x10;

        /// <summary>
        /// Parses one Maddog SimConnect Client Data block into an MCDU screen.
        /// </summary>
        /// <param name="clientData"></param>
        /// <param name="screen"></param>
        /// <returns>True if the data was long enough to parse.</returns>
        public static bool ParseClientDataToScreen(byte[]? clientData, Screen? screen)
        {
            var result = false;

            if(clientData != null && clientData.Length >= ClientDataSize && screen != null) {
                var cduType = clientData[ClientDataTypeOffset];

                screen.Clear();
                for(var row = 0;row < Metrics.Lines;++row) {
                    screen.Goto(row, 0);

                    for(var column = 0;column < Metrics.Columns;++column) {
                        var cellIndex = (row * Metrics.Columns) + column;
                        var character = (char)clientData[ClientDataDisplayOffset + cellIndex];
                        var attribute = clientData[ClientDataAttributesOffset + cellIndex];

                        screen.Colour = CduTypeUsesHoneywellColours(cduType)
                            ? Colour.Green
                            : AttributeToColour(attribute);
                        screen.Small = (attribute & _FlagSmallFont) != 0;
                        screen.Put(NormaliseClientDataCharacter(character, cduType), advanceColumn: true);
                    }
                }

                screen.Goto(0, 0);
                screen.Small = false;
                screen.Colour = CduTypeUsesHoneywellColours(cduType)
                    ? Colour.Green
                    : Colour.White;
                result = true;
            }

            return result;
        }

        /// <summary>
        /// Converts a CDU key into Maddog's native FMS event ID, or -1 if it is not represented.
        /// </summary>
        /// <param name="key"></param>
        /// <returns></returns>
        public static int ToNativeFmsEventId(CduKey key)
        {
            switch(key) {
                case CduKey.LineSelectLeft1:    return 1;
                case CduKey.LineSelectLeft2:    return 2;
                case CduKey.LineSelectLeft3:    return 3;
                case CduKey.LineSelectLeft4:    return 4;
                case CduKey.LineSelectLeft5:    return 5;
                case CduKey.LineSelectLeft6:    return 6;
                case CduKey.LineSelectRight1:   return 7;
                case CduKey.LineSelectRight2:   return 8;
                case CduKey.LineSelectRight3:   return 9;
                case CduKey.LineSelectRight4:   return 10;
                case CduKey.LineSelectRight5:   return 11;
                case CduKey.LineSelectRight6:   return 12;

                case CduKey.Init:
                case CduKey.InitRef:            return 13;
                case CduKey.Dir:                return 14;
                case CduKey.FPln:
                case CduKey.Rte:                return 15;
                case CduKey.Legs:               return 16;
                case CduKey.Clb:                return 17;
                case CduKey.Crz:                return 18;
                case CduKey.Des:
                case CduKey.VNav:               return 19;
                case CduKey.PrevPage:
                case CduKey.LeftArrow:          return 21;
                case CduKey.NextPage:
                case CduKey.RightArrow:         return 22;
                case CduKey.McduMenu:
                case CduKey.Menu:               return 23;
                case CduKey.Fix:                return 24;
                case CduKey.Airport:
                case CduKey.DepArr:             return 25;
                case CduKey.Hold:               return 26;
                case CduKey.Prog:               return 27;
                case CduKey.Exec:               return 28;

                case CduKey.Digit1:             return 29;
                case CduKey.Digit2:             return 30;
                case CduKey.Digit3:             return 31;
                case CduKey.Digit4:             return 32;
                case CduKey.Digit5:             return 33;
                case CduKey.Digit6:             return 34;
                case CduKey.Digit7:             return 35;
                case CduKey.Digit8:             return 36;
                case CduKey.Digit9:             return 37;
                case CduKey.DecimalPoint:       return 38;
                case CduKey.Digit0:             return 39;
                case CduKey.PositiveNegative:   return 40;

                case CduKey.A:                  return 41;
                case CduKey.B:                  return 42;
                case CduKey.C:                  return 43;
                case CduKey.D:                  return 44;
                case CduKey.E:                  return 45;
                case CduKey.F:                  return 46;
                case CduKey.G:                  return 47;
                case CduKey.H:                  return 48;
                case CduKey.I:                  return 49;
                case CduKey.J:                  return 50;
                case CduKey.K:                  return 51;
                case CduKey.L:                  return 52;
                case CduKey.M:                  return 53;
                case CduKey.N:                  return 54;
                case CduKey.O:                  return 55;
                case CduKey.P:                  return 56;
                case CduKey.Q:                  return 57;
                case CduKey.R:                  return 58;
                case CduKey.S:                  return 59;
                case CduKey.T:                  return 60;
                case CduKey.U:                  return 61;
                case CduKey.V:                  return 62;
                case CduKey.W:                  return 63;
                case CduKey.X:                  return 64;
                case CduKey.Y:                  return 65;
                case CduKey.Z:                  return 66;

                case CduKey.Space:              return 67;
                case CduKey.Del:
                case CduKey.Ovfy:               return 68;
                case CduKey.Slash:              return 69;
                case CduKey.Clr:                return 70;

                default:                        return -1;
            }
        }

        /// <summary>
        /// True if a native Maddog FMS key needs a release event.
        /// </summary>
        /// <param name="key"></param>
        /// <returns></returns>
        public static bool NeedsNativeFmsReleaseEvent(CduKey key) => key == CduKey.Clr;

        private static bool CduTypeUsesHoneywellColours(byte cduType) => cduType == _CduTypeHoneywell;

        private static Colour AttributeToColour(byte attribute)
        {
            if((attribute & _FlagReverseVideo) != 0) {
                return Colour.Grey;
            }

            switch(attribute & _ColourMask) {
                case 0:     return Colour.Black;
                case 1:     return Colour.Cyan;
                case 2:     return Colour.Red;
                case 3:     return Colour.Magenta;
                case 4:     return Colour.Green;
                case 5:     return Colour.Cyan;
                case 6:     return Colour.Amber;
                case 7:     return Colour.White;
                default:    return Colour.White;
            }
        }

        private static char NormaliseClientDataCharacter(char ch, byte cduType)
        {
            switch(ch) {
                case '{':
                    return '[';
                case '}':
                    return ']';
                case '[':
                    return '☐';
                case '$':
                    return CduTypeUsesHoneywellColours(cduType) ? '°' : ch;
                case '!':
                    return CduTypeUsesHoneywellColours(cduType) ? '↓' : ch;
                case '\0':
                case '\r':
                case '\n':
                    return ' ';
                default:
                    return ch;
            }
        }
    }
}
