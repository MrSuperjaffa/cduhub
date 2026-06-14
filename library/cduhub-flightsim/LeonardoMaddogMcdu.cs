// Copyright © 2026 onwards, Andrew Whewell
// All rights reserved.
//
// Redistribution and use of this software in source and binary forms, with or without modification, are permitted provided that the following conditions are met:
//    * Redistributions of source code must retain the above copyright notice, this list of conditions and the following disclaimer.
//    * Redistributions in binary form must reproduce the above copyright notice, this list of conditions and the following disclaimer in the documentation and/or other materials provided with the distribution.
//    * Neither the name of the author nor the names of the program's contributors may be used to endorse or promote products derived from this software without specific prior written permission.
//
// THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDERS AND CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

using System;
using System.Threading;
using System.Threading.Tasks;
using McduDotNet;
using McduDotNet.FlightSim;

namespace Cduhub.FlightSim
{
    /// <summary>
    /// Manages the connection to Leonardo Fly the Maddog FMS data exposed through SimConnect Client Data.
    /// </summary>
    public class LeonardoMaddogMcdu : SimulatedMcdus, IDisposable
    {
        private const uint _CaptainClientDataSnapshotRequestId = 1085;
        private const uint _FirstOfficerClientDataSnapshotRequestId = 1086;
        private const uint _CaptainFmsEventDefinitionId = 900;
        private const uint _FirstOfficerFmsEventDefinitionId = 901;
        private const uint _CaptainExecAnnunciatorDefinitionId = 902;
        private const uint _FirstOfficerExecAnnunciatorDefinitionId = 903;
        private const uint _CaptainExecAnnunciatorRequestId = 1092;
        private const uint _FirstOfficerExecAnnunciatorRequestId = 1093;

        private readonly object _ConnectionLock = new();
        private CancellationTokenSource? _CancellationTokenSource;
        private Task? _DispatchTask;
        private SimConnectNative? _SimConnect;

        /// <inheritdoc/>
        public override string FlightSimulatorName => FlightSimulatorNames.MSFS2020_2024;

        /// <inheritdoc/>
        public override string AircraftName => "Leonardo Maddog";

        /// <inheritdoc/>
        public override DeviceType TargetDeviceType => DeviceType.Boeing737NGPfp;

        /// <inheritdoc/>
        public override SimulatorMcduBuffer PilotBuffer { get; } = new();

        /// <inheritdoc/>
        public override SimulatorMcduBuffer FirstOfficerBuffer { get; } = new();

        /// <summary>
        /// The delay between SimConnect dispatch polls.
        /// </summary>
        public int DispatchIntervalMilliseconds { get; set; } = 50;

        /// <summary>
        /// The delay between Maddog client-data display snapshot requests.
        /// </summary>
        public int DisplayPollIntervalMilliseconds { get; set; } = 250;

        /// <summary>
        /// The shared path to SimConnect.dll, or an empty string to auto-detect it.
        /// </summary>
        public string SimConnectDllPath { get; set; } = "";

        /// <summary>
        /// The last connection error raised while opening or dispatching SimConnect.
        /// </summary>
        public string? LastConnectionError { get; private set; }

        /// <summary>
        /// Creates a new object.
        /// </summary>
        /// <param name="equipmentLocation"></param>
        /// <param name="masterScreen"></param>
        /// <param name="masterLamps"></param>
        public LeonardoMaddogMcdu(EquipmentLocation equipmentLocation, Screen masterScreen, CduLamps masterLamps)
            : base(equipmentLocation, masterScreen, masterLamps)
        {
        }

        ~LeonardoMaddogMcdu() => Dispose(false);

        /// <inheritdoc/>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if(disposing) {
                DisposeConnection();
            }
        }

        /// <inheritdoc/>
        public override void ReconnectToSimulator()
        {
            DisposeConnection();
            _CancellationTokenSource = new CancellationTokenSource();
            _DispatchTask = Task.Run(() => RunDispatchLoop(_CancellationTokenSource.Token));
        }

        /// <inheritdoc/>
        public override void SendKeyToSimulator(CduKey key, bool pressed)
        {
            var eventId = LeonardoMaddogFms.ToNativeFmsEventId(key);
            if(eventId == -1) {
                return;
            }
            if(!pressed && !LeonardoMaddogFms.NeedsNativeFmsReleaseEvent(key)) {
                return;
            }

            var eventCode = (pressed ? LeonardoMaddogFms.NativePressEventBase : LeonardoMaddogFms.NativeReleaseEventBase)
                + eventId;

            try {
                lock(_ConnectionLock) {
                    if(_SimConnect != null) {
                        SendMaddogFmsEvent(_SimConnect, SelectedBufferEquipmentLocation, eventCode);
                    }
                }
            } catch(Exception ex) {
                LastConnectionError = FormatConnectionException(ex);
                RecordConnectionState(ConnectionState.Disconnected);
            }
        }

        private void DisposeConnection()
        {
            var cts = _CancellationTokenSource;
            var dispatchTask = _DispatchTask;

            _CancellationTokenSource = null;
            _DispatchTask = null;

            if(cts != null) {
                RecordConnectionState(ConnectionState.Disconnecting);
                try {
                    cts.Cancel();
                    dispatchTask?.Wait(5000);
                } catch {
                    ;
                } finally {
                    cts.Dispose();
                }
            }

            lock(_ConnectionLock) {
                if(_SimConnect != null) {
                    _SimConnect.ClientDataReceived -= SimConnect_ClientDataReceived;
                    _SimConnect.SimObjectDataReceived -= SimConnect_SimObjectDataReceived;
                    _SimConnect.Dispose();
                    _SimConnect = null;
                }
            }

            RecordConnectionState(ConnectionState.Disconnected);
        }

        private async Task RunDispatchLoop(CancellationToken cancellationToken)
        {
            while(!cancellationToken.IsCancellationRequested) {
                SimConnectNative? simConnect = null;
                try {
                    LastConnectionError = null;
                    RecordConnectionState(ConnectionState.Connecting);

                    simConnect = new SimConnectNative("CDU Hub Leonardo Maddog", SimConnectDllPath);
                    simConnect.ClientDataReceived += SimConnect_ClientDataReceived;
                    simConnect.SimObjectDataReceived += SimConnect_SimObjectDataReceived;
                    ConfigureSimConnect(simConnect);

                    lock(_ConnectionLock) {
                        _SimConnect = simConnect;
                    }

                    RecordConnectionState(ConnectionState.Connected);

                    var nextDisplayPollUtc = DateTime.UtcNow;
                    while(!cancellationToken.IsCancellationRequested && !simConnect.QuitReceived) {
                        var nowUtc = DateTime.UtcNow;
                        if(nowUtc >= nextDisplayPollUtc) {
                            RequestDisplaySnapshot(simConnect);
                            RequestLampSnapshot(simConnect);
                            nextDisplayPollUtc = nowUtc.AddMilliseconds(Math.Max(50, DisplayPollIntervalMilliseconds));
                        }

                        simConnect.DispatchMessages();
                        await Task.Delay(Math.Max(10, DispatchIntervalMilliseconds), cancellationToken);
                    }
                } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                    break;
                } catch(Exception ex) {
                    LastConnectionError = FormatConnectionException(ex);
                    RecordConnectionState(ConnectionState.Disconnected);
                    await DelayAfterFailedConnection(cancellationToken);
                } finally {
                    lock(_ConnectionLock) {
                        if(_SimConnect == simConnect) {
                            _SimConnect = null;
                        }
                    }
                    if(simConnect != null) {
                        simConnect.ClientDataReceived -= SimConnect_ClientDataReceived;
                        simConnect.SimObjectDataReceived -= SimConnect_SimObjectDataReceived;
                        simConnect.Dispose();
                    }
                }
            }
        }

        private static void ConfigureSimConnect(SimConnectNative simConnect)
        {
            MapClientData(
                simConnect,
                LeonardoMaddogFms.CaptainClientDataName,
                LeonardoMaddogFms.CaptainClientDataId,
                LeonardoMaddogFms.CaptainClientDataDefinitionId
            );
            MapClientData(
                simConnect,
                LeonardoMaddogFms.FirstOfficerClientDataName,
                LeonardoMaddogFms.FirstOfficerClientDataId,
                LeonardoMaddogFms.FirstOfficerClientDataDefinitionId
            );

            simConnect.AddDoubleDataDefinition(
                _CaptainFmsEventDefinitionId,
                LeonardoMaddogFms.CaptainFmsEventVariable,
                "number"
            );
            simConnect.AddDoubleDataDefinition(
                _FirstOfficerFmsEventDefinitionId,
                LeonardoMaddogFms.FirstOfficerFmsEventVariable,
                "number"
            );
            simConnect.AddDoubleDataDefinition(
                _CaptainExecAnnunciatorDefinitionId,
                LeonardoMaddogFms.CaptainExecAnnunciatorVariable,
                "number"
            );
            simConnect.AddDoubleDataDefinition(
                _FirstOfficerExecAnnunciatorDefinitionId,
                LeonardoMaddogFms.FirstOfficerExecAnnunciatorVariable,
                "number"
            );
        }

        private static void MapClientData(SimConnectNative simConnect, string clientDataName, int clientDataId, int definitionId)
        {
            simConnect.MapClientData(
                clientDataName,
                clientDataId,
                definitionId,
                LeonardoMaddogFms.ClientDataSize
            );
            simConnect.RequestClientDataSnapshot(
                clientDataName,
                clientDataId,
                (uint)clientDataId + 1000,
                definitionId
            );
            simConnect.RequestClientDataChanges(
                clientDataName,
                clientDataId,
                (uint)clientDataId,
                definitionId
            );
        }

        private static void RequestDisplaySnapshot(SimConnectNative simConnect)
        {
            simConnect.RequestClientDataSnapshot(
                LeonardoMaddogFms.CaptainClientDataName,
                LeonardoMaddogFms.CaptainClientDataId,
                _CaptainClientDataSnapshotRequestId,
                LeonardoMaddogFms.CaptainClientDataDefinitionId
            );
            simConnect.RequestClientDataSnapshot(
                LeonardoMaddogFms.FirstOfficerClientDataName,
                LeonardoMaddogFms.FirstOfficerClientDataId,
                _FirstOfficerClientDataSnapshotRequestId,
                LeonardoMaddogFms.FirstOfficerClientDataDefinitionId
            );
        }

        private static void RequestLampSnapshot(SimConnectNative simConnect)
        {
            simConnect.RequestDoubleDataOnUserObject(
                _CaptainExecAnnunciatorRequestId,
                _CaptainExecAnnunciatorDefinitionId,
                "request Maddog captain EXEC annunciator"
            );
            simConnect.RequestDoubleDataOnUserObject(
                _FirstOfficerExecAnnunciatorRequestId,
                _FirstOfficerExecAnnunciatorDefinitionId,
                "request Maddog first-officer EXEC annunciator"
            );
        }

        private static void SendMaddogFmsEvent(SimConnectNative simConnect, EquipmentLocation equipmentLocation, int eventCode)
        {
            var definitionId = equipmentLocation == EquipmentLocation.FirstOfficer
                ? _FirstOfficerFmsEventDefinitionId
                : _CaptainFmsEventDefinitionId;

            simConnect.SetDoubleDataOnUserObject(
                definitionId,
                eventCode,
                "send Maddog FMS key event"
            );
        }

        private static string FormatConnectionException(Exception ex)
        {
            var baseException = ex.GetBaseException();
            switch(baseException) {
                case DllNotFoundException _:
                    return "SimConnect.dll not found";
                case BadImageFormatException _:
                    return "SimConnect bitness mismatch";
                default:
                    return baseException.Message;
            }
        }

        private async Task DelayAfterFailedConnection(CancellationToken cancellationToken)
        {
            try {
                await Task.Delay(1000, cancellationToken);
            } catch(OperationCanceledException) {
                ;
            }
        }

        private void SimConnect_ClientDataReceived(object sender, SimConnectClientDataReceivedEventArgs e)
        {
            var refreshSelectedScreen = false;

            switch((int)e.DefinitionId) {
                case LeonardoMaddogFms.CaptainClientDataDefinitionId:
                    if(LeonardoMaddogFms.ParseClientDataToScreen(e.Data, PilotBuffer.Screen)) {
                        refreshSelectedScreen = SelectedBuffer.Screen == PilotBuffer.Screen;
                    }
                    break;
                case LeonardoMaddogFms.FirstOfficerClientDataDefinitionId:
                    if(LeonardoMaddogFms.ParseClientDataToScreen(e.Data, FirstOfficerBuffer.Screen)) {
                        refreshSelectedScreen = SelectedBuffer.Screen == FirstOfficerBuffer.Screen;
                    }
                    break;
            }

            RecordMessageReceivedFromSimulator();

            if(refreshSelectedScreen) {
                RefreshSelectedScreen();
            }
        }

        private void SimConnect_SimObjectDataReceived(object sender, SimConnectSimObjectDataReceivedEventArgs e)
        {
            var refreshSelectedLamps = false;

            switch(e.DefinitionId) {
                case _CaptainExecAnnunciatorDefinitionId:
                    if(SetExecLamp(PilotBuffer, e.Value)) {
                        refreshSelectedLamps = SelectedBuffer.Lamps == PilotBuffer.Lamps;
                    }
                    break;
                case _FirstOfficerExecAnnunciatorDefinitionId:
                    if(SetExecLamp(FirstOfficerBuffer, e.Value)) {
                        refreshSelectedLamps = SelectedBuffer.Lamps == FirstOfficerBuffer.Lamps;
                    }
                    break;
            }

            RecordMessageReceivedFromSimulator();

            if(refreshSelectedLamps) {
                RefreshSelectedLamps();
            }
        }

        private static bool SetExecLamp(SimulatorMcduBuffer buffer, double value)
        {
            var on = value >= 0.5;
            var result = buffer.Lamps.Exec != on;

            if(result) {
                buffer.Lamps.Exec = on;
            }

            return result;
        }
    }
}
