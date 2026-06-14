// Copyright © 2026 onwards, Andrew Whewell
// All rights reserved.
//
// Redistribution and use of this software in source and binary forms, with or without modification, are permitted provided that the following conditions are met:
//    * Redistributions of source code must retain the above copyright notice, this list of conditions and the following disclaimer.
//    * Redistributions in binary form must reproduce the above copyright notice, this list of conditions and the following disclaimer in the documentation and/or other materials provided with the distribution.
//    * Neither the name of the author nor the names of the program's contributors may be used to endorse or promote products derived from this software without specific prior written permission.
//
// THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDERS AND CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

using Cduhub.Config;
using Cduhub.Pages.Init;

namespace Cduhub.Pages.FlightSimulator
{
    class MaddogInit_Page : CommonSettingsPage<MaddogSettings>
    {
        protected override string Title => "MADDOG CONFIG";

        public MaddogInit_Page(Hub hub) : base(hub)
        {
            LeftOption("DISPATCH MS", () => _Settings?.DispatchIntervalMilliseconds.ToString() ?? "", CopyScratchpadToDispatchInterval);
            LeftOption("POLL MS", () => _Settings?.DisplayPollIntervalMilliseconds.ToString() ?? "", CopyScratchpadToDisplayPollInterval);
            LeftOption("FONT", () => _Settings?.Font.FontName ?? "", CycleFont);
            LeftOption("PALETTE", () => _Settings?.PaletteName ?? "", CyclePalette);

            RightOption("WIDTH", () => _Settings == null ? "" : _Form.YesNo(_Settings.Font.UseFullWidth), ToggleFullWidth);
        }

        private void CopyScratchpadToDispatchInterval()
        {
            if(_Settings == null) return;

            _Form.IntegerFromScratchpad(
                Scratchpad,
                v => _Settings.DispatchIntervalMilliseconds = v,
                min: 10,
                max: 1000
            );
        }

        private void CopyScratchpadToDisplayPollInterval()
        {
            if(_Settings == null) return;

            _Form.IntegerFromScratchpad(
                Scratchpad,
                v => _Settings.DisplayPollIntervalMilliseconds = v,
                min: 50,
                max: 5000
            );
        }

        private void CycleFont()
        {
            if(_Settings == null) return;

            _Form.CycleFontNames(
                _Settings.Font.FontName,
                v => _Settings.Font.FontName = v,
                includeDefaultFontName: false
            );
        }

        private void ToggleFullWidth()
        {
            if(_Settings == null) return;

            _Form.ToggleBool(
                _Settings.Font.UseFullWidth,
                v => _Settings.Font.UseFullWidth = v
            );
        }

        private void CyclePalette()
        {
            if(_Settings == null) return;

            _Form.CyclePaletteNames(
                _Settings.PaletteName,
                v => _Settings.PaletteName = v,
                includeDefaultPaletteName: false
            );
        }
    }
}
