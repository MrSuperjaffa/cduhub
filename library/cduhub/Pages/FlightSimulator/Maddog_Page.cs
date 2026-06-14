// Copyright © 2026 onwards, Andrew Whewell
// All rights reserved.
//
// Redistribution and use of this software in source and binary forms, with or without modification, are permitted provided that the following conditions are met:
//    * Redistributions of source code must retain the above copyright notice, this list of conditions and the following disclaimer.
//    * Redistributions in binary form must reproduce the above copyright notice, this list of conditions and the following disclaimer in the documentation and/or other materials provided with the distribution.
//    * Neither the name of the author nor the names of the program's contributors may be used to endorse or promote products derived from this software without specific prior written permission.
//
// THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

using Cduhub.Config;
using Cduhub.FlightSim;
using McduDotNet;
using System;
using System.Collections.Generic;

namespace Cduhub.Pages.FlightSimulator
{
    class Maddog_Page : CommonFlightSimPage
    {
        private LeonardoMaddogMcdu? _Maddog;

        public override DeviceType SimulatorDeviceType => DeviceType.Boeing737NGPfp;

        public override FontReference PageFont => SettingsFont<MaddogSettings>(r => r.Font);

        public override Palette Palette => SettingsPalette<MaddogSettings>(r => r.PaletteName);

        public Maddog_Page(Hub hub) : base(hub)
        {
        }

        protected override void Connect()
        {
            Disconnect();

            var settings = ConfigStorage.Load<MaddogSettings>();
            var cduhubSettings = ConfigStorage.Load<CduhubSettings>();
            var mcdu = new LeonardoMaddogMcdu(
                _Hub.ConnectedDevice?.EquipmentLocation ?? EquipmentLocation.Captain,
                Screen,
                Lamps
            ) {
                DispatchIntervalMilliseconds = settings.DispatchIntervalMilliseconds,
                DisplayPollIntervalMilliseconds = settings.DisplayPollIntervalMilliseconds,
                SimConnectDllPath = cduhubSettings.SimConnect.DllPath,
            };
            _Maddog = mcdu;
            ShowMaddogConnectionState();
            mcdu.DisplayRefreshRequired += Maddog_DisplayRefreshRequired;
            mcdu.LedsRefreshRequired += Maddog_LedsRefreshRequired;
            mcdu.ConnectionStateChanged += Maddog_ConnectionStateChanged;

            ConnectedFlightSimulators.AddFlightSimulatorMcdu(mcdu);
            mcdu.ReconnectToSimulator();
        }

        protected override void Disconnect()
        {
            if(_Maddog != null) {
                var reference = _Maddog;
                _Maddog = null;

                try {
                    reference.DisplayRefreshRequired -= Maddog_DisplayRefreshRequired;
                    reference.LedsRefreshRequired -= Maddog_LedsRefreshRequired;
                    reference.Dispose();
                    reference.ConnectionStateChanged -= Maddog_ConnectionStateChanged;
                    ConnectedFlightSimulators.RemoveFlightSimulatorMcdu(reference);
                } catch {
                    ;
                }
            }
        }

        public override void OnKeyDown(CduKey key)
        {
            if(key.ToCommonKey() != _Hub.InterruptKey1) {
                _Maddog?.SendKeyToSimulator(Translate(key), pressed: true);
            } else {
                _Maddog?.AdvanceSelectedBufferProductId();
            }
        }

        public override void OnKeyUp(CduKey key)
        {
            if(key.ToCommonKey() != _Hub.InterruptKey1) {
                _Maddog?.SendKeyToSimulator(Translate(key), pressed: false);
            }
        }

        private void Maddog_DisplayRefreshRequired(object sender, System.EventArgs e) => RefreshDisplay();

        private void Maddog_LedsRefreshRequired(object sender, System.EventArgs e) => RefreshLamps();

        private void Maddog_ConnectionStateChanged(object sender, System.EventArgs e)
        {
            ShowMaddogConnectionState();
        }

        private void ShowMaddogConnectionState()
        {
            var connectionState = _Maddog?.ConnectionState ?? ConnectionState.Disconnected;
            var lastConnectionError = _Maddog?.LastConnectionError;
            var countMessages = _Maddog?.CountMessagesFromSimulator ?? 0;

            if(connectionState == ConnectionState.Disconnected && !String.IsNullOrWhiteSpace(lastConnectionError)) {
                var nonNullConnectionError = lastConnectionError ?? "";
                var lines = new List<string>() {
                    "<grey>WAITING",
                };
                foreach(var errorLine in SplitErrorTextForDisplay(nonNullConnectionError)) {
                    lines.Add($"<amber><small>{errorLine}");
                }
                lines.Add($"<grey><small>({_Hub.InterruptKey2Name} TO QUIT)");
                FullPageStatusMessage(lines.ToArray());
            } else if(connectionState == ConnectionState.Connected && countMessages == 0) {
                FullPageStatusMessage(
                    "<grey>CONNECTED",
                    "<amber><small>WAITING FOR DATA",
                    $"<grey><small>({_Hub.InterruptKey2Name} TO QUIT)"
                );
            } else {
                ShowConnectionState(connectionState);
            }
        }

        private static IEnumerable<string> SplitErrorTextForDisplay(string text)
        {
            text = MakeDisplaySafe(text);
            var countLines = 0;
            while(text.Length > 0 && countLines < 3) {
                var length = Math.Min(24, text.Length);
                var line = text.Substring(0, length).Trim();
                if(countLines == 2 && text.Length > length && line.Length > 3) {
                    line = line.Substring(0, line.Length - 3) + "...";
                }
                if(line.Length > 0) {
                    yield return line;
                    ++countLines;
                }
                text = text.Length > length
                    ? text.Substring(length).Trim()
                    : "";
            }
        }

        private static string MakeDisplaySafe(string text)
        {
            return text
                .Replace('<', '(')
                .Replace('>', ')')
                .Replace('\r', ' ')
                .Replace('\n', ' ')
                .Trim();
        }
    }
}
