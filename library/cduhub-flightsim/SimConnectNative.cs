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
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Cduhub.FlightSim
{
    class SimConnectClientDataReceivedEventArgs : EventArgs
    {
        public uint DefinitionId { get; }

        public byte[] Data { get; }

        public SimConnectClientDataReceivedEventArgs(uint definitionId, byte[] data)
        {
            DefinitionId = definitionId;
            Data = data;
        }
    }

    class SimConnectSimObjectDataReceivedEventArgs : EventArgs
    {
        public uint DefinitionId { get; }

        public double Value { get; }

        public SimConnectSimObjectDataReceivedEventArgs(uint definitionId, double value)
        {
            DefinitionId = definitionId;
            Value = value;
        }
    }

    sealed class SimConnectNative : IDisposable
    {
        private const string _SimConnectDllFileName = "SimConnect.dll";
        private const string _GameConfigStoreChildrenRegistryKey = @"System\GameConfigStore\Children";
        private const string _MatchedExeFullPathValueName = "MatchedExeFullPath";
        private const uint _SimConnectObjectIdUser = 0;

        private static readonly object _LoadLibraryLock = new();
        private static IntPtr _SimConnectLibraryHandle;
        private static string? _SimConnectLibraryPath;

        private readonly SimConnectDispatchProc _DispatchProc;
        private readonly object _SyncLock = new();
        private IntPtr _Handle;

        public bool IsOpen => _Handle != IntPtr.Zero;

        public bool QuitReceived { get; private set; }

        public event EventHandler<SimConnectClientDataReceivedEventArgs>? ClientDataReceived;

        public event EventHandler<SimConnectSimObjectDataReceivedEventArgs>? SimObjectDataReceived;

        public SimConnectNative(string clientName, string? simConnectDllPath)
        {
            EnsureSimConnectLibraryLoaded(simConnectDllPath);

            _DispatchProc = DispatchProc;
            Check(
                SimConnect_Open(
                    out _Handle,
                    clientName,
                    IntPtr.Zero,
                    0,
                    IntPtr.Zero,
                    0
                ),
                "open SimConnect"
            );
        }

        ~SimConnectNative() => Dispose(false);

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        private void Dispose(bool disposing)
        {
            lock(_SyncLock) {
                if(_Handle != IntPtr.Zero) {
                    SimConnect_Close(_Handle);
                    _Handle = IntPtr.Zero;
                }
            }
        }

        private static void EnsureSimConnectLibraryLoaded(string? preferredSimConnectDllPath)
        {
            lock(_LoadLibraryLock) {
                if(_SimConnectLibraryHandle != IntPtr.Zero) {
                    return;
                }

                foreach(var candidatePath in BuildSimConnectDllCandidatePaths(preferredSimConnectDllPath)) {
                    if(File.Exists(candidatePath)) {
                        var handle = LoadLibrary(candidatePath);
                        if(handle == IntPtr.Zero) {
                            throw new InvalidOperationException(
                                $"Could not load SimConnect.dll from '{candidatePath}', Windows error {Marshal.GetLastWin32Error()}"
                            );
                        }

                        _SimConnectLibraryHandle = handle;
                        _SimConnectLibraryPath = candidatePath;
                        return;
                    }
                }

                throw new DllNotFoundException(
                    $"Could not find {_SimConnectDllFileName}. Set the shared SimConnect DLL path or run MSFS once so Windows records it under HKEY_CURRENT_USER\\{_GameConfigStoreChildrenRegistryKey}."
                );
            }
        }

        private static IEnumerable<string> BuildSimConnectDllCandidatePaths(string? preferredSimConnectDllPath)
        {
            foreach(var path in ExpandSimConnectDllCandidatePaths(preferredSimConnectDllPath)) {
                yield return path;
            }

            foreach(var path in BuildGameConfigStoreSimConnectDllCandidatePaths()) {
                yield return path;
            }
        }

        private static IEnumerable<string> ExpandSimConnectDllCandidatePaths(string? path)
        {
            if(!String.IsNullOrWhiteSpace(path)) {
                var expandedPath = Environment.ExpandEnvironmentVariables((path ?? "").Trim().Trim('"'));
                if(!String.IsNullOrWhiteSpace(expandedPath)) {
                    if(String.Equals(Path.GetFileName(expandedPath), _SimConnectDllFileName, StringComparison.OrdinalIgnoreCase)) {
                        yield return expandedPath;
                    } else {
                        var folder = Directory.Exists(expandedPath) || !Path.HasExtension(expandedPath)
                            ? expandedPath
                            : Path.GetDirectoryName(expandedPath);
                        if(!String.IsNullOrWhiteSpace(folder)) {
                            yield return Path.Combine(folder, _SimConnectDllFileName);
                        }
                    }
                }
            }
        }

        private static IEnumerable<string> BuildGameConfigStoreSimConnectDllCandidatePaths()
        {
            if(!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) {
                yield break;
            }

            using(var childrenKey = TryOpenCurrentUserSubKey(_GameConfigStoreChildrenRegistryKey)) {
                if(childrenKey == null) {
                    yield break;
                }

                foreach(var path in ReadMatchedExeFullPathSimConnectCandidates(childrenKey)) {
                    yield return path;
                }

                foreach(var childName in GetRegistrySubKeyNames(childrenKey)) {
                    using(var childKey = TryOpenSubKey(childrenKey, childName)) {
                        foreach(var path in ReadMatchedExeFullPathSimConnectCandidates(childKey)) {
                            yield return path;
                        }
                    }
                }
            }
        }

        private static RegistryKey? TryOpenCurrentUserSubKey(string subKeyName)
        {
            try {
                return Registry.CurrentUser.OpenSubKey(subKeyName);
            } catch {
                return null;
            }
        }

        private static RegistryKey? TryOpenSubKey(RegistryKey? baseKey, string subKeyName)
        {
            if(baseKey == null) {
                return null;
            }

            try {
                return baseKey.OpenSubKey(subKeyName);
            } catch {
                return null;
            }
        }

        private static IEnumerable<string> ReadMatchedExeFullPathSimConnectCandidates(RegistryKey? key)
        {
            var matchedExeFullPath = ReadRegistryStringValue(key, _MatchedExeFullPathValueName);

            if(IsMicrosoftFlightSimulatorExecutablePath(matchedExeFullPath)) {
                foreach(var path in ExpandSimConnectDllCandidatePaths(matchedExeFullPath)) {
                    yield return path;
                }
            }
        }

        private static string? ReadRegistryStringValue(RegistryKey? key, string valueName)
        {
            if(key == null) {
                return null;
            }

            try {
                return key.GetValue(valueName) as string;
            } catch {
                return null;
            }
        }

        private static bool IsMicrosoftFlightSimulatorExecutablePath(string? path)
        {
            if(String.IsNullOrWhiteSpace(path)) {
                return false;
            }

            var trimmedPath = (path ?? "").Trim().Trim('"');
            var fileName = Path.GetFileName(trimmedPath);

            return String.Equals(fileName, "FlightSimulator.exe", StringComparison.OrdinalIgnoreCase)
                || String.Equals(fileName, "FlightSimulator2024.exe", StringComparison.OrdinalIgnoreCase)
                || String.Equals(fileName, "fs2020.exe", StringComparison.OrdinalIgnoreCase)
                || String.Equals(fileName, "fs2024.exe", StringComparison.OrdinalIgnoreCase)
                || ContainsIgnoreCase(trimmedPath, "Microsoft Flight Simulator")
                || ContainsIgnoreCase(trimmedPath, "Microsoft.FlightSimulator")
                || ContainsIgnoreCase(trimmedPath, "MicrosoftFlightSimulator")
                || ContainsIgnoreCase(trimmedPath, "Microsoft.Limitless");
        }

        private static bool ContainsIgnoreCase(string text, string value)
        {
            return text.IndexOf(value, StringComparison.OrdinalIgnoreCase) != -1;
        }

        private static IEnumerable<string> GetRegistrySubKeyNames(RegistryKey key)
        {
            string[] result;
            try {
                result = key.GetSubKeyNames();
            } catch {
                result = Array.Empty<string>();
            }

            return result;
        }

        public void DispatchMessages()
        {
            lock(_SyncLock) {
                if(_Handle != IntPtr.Zero) {
                    Check(
                        SimConnect_CallDispatch(_Handle, _DispatchProc, IntPtr.Zero),
                        "dispatch SimConnect messages"
                    );
                }
            }
        }

        public void MapClientData(string clientDataName, int clientDataId, int definitionId, int dataSize)
        {
            Check(
                SimConnect_MapClientDataNameToID(_Handle, clientDataName, (uint)clientDataId),
                $"map client data '{clientDataName}'"
            );
            Check(
                SimConnect_AddToClientDataDefinition(
                    _Handle,
                    (uint)definitionId,
                    0,
                    (uint)dataSize,
                    0,
                    0
                ),
                $"define client data '{clientDataName}'"
            );
        }

        public void RequestClientDataSnapshot(string clientDataName, int clientDataId, uint requestId, int definitionId)
        {
            lock(_SyncLock) {
                if(_Handle != IntPtr.Zero) {
                    Check(
                        SimConnect_RequestClientData(
                            _Handle,
                            (uint)clientDataId,
                            requestId,
                            (uint)definitionId,
                            SimConnectClientDataPeriod.Once,
                            SimConnectClientDataRequestFlags.Default,
                            0,
                            0,
                            0
                        ),
                        $"request client data snapshot '{clientDataName}'"
                    );
                }
            }
        }

        public void RequestClientDataChanges(string clientDataName, int clientDataId, uint requestId, int definitionId)
        {
            lock(_SyncLock) {
                if(_Handle != IntPtr.Zero) {
                    Check(
                        SimConnect_RequestClientData(
                            _Handle,
                            (uint)clientDataId,
                            requestId,
                            (uint)definitionId,
                            SimConnectClientDataPeriod.OnSet,
                            SimConnectClientDataRequestFlags.Changed,
                            0,
                            0,
                            0
                        ),
                        $"request client data '{clientDataName}'"
                    );
                }
            }
        }

        public void AddDoubleDataDefinition(uint definitionId, string variableName, string unitsName)
        {
            Check(
                SimConnect_AddToDataDefinition(
                    _Handle,
                    definitionId,
                    variableName,
                    unitsName,
                    SimConnectDataType.Float64,
                    0,
                    0
                ),
                $"define data '{variableName}'"
            );
        }

        public void SetDoubleDataOnUserObject(uint definitionId, double value, string action)
        {
            lock(_SyncLock) {
                if(_Handle != IntPtr.Zero) {
                    Check(
                        SimConnect_SetDataOnSimObject(
                            _Handle,
                            definitionId,
                            _SimConnectObjectIdUser,
                            SimConnectDataSetFlags.Default,
                            0,
                            sizeof(double),
                            ref value
                        ),
                        action
                    );
                }
            }
        }

        public void RequestDoubleDataOnUserObject(uint requestId, uint definitionId, string action)
        {
            lock(_SyncLock) {
                if(_Handle != IntPtr.Zero) {
                    Check(
                        SimConnect_RequestDataOnSimObject(
                            _Handle,
                            requestId,
                            definitionId,
                            _SimConnectObjectIdUser,
                            SimConnectPeriod.Once,
                            SimConnectDataRequestFlags.Default,
                            0,
                            0,
                            0
                        ),
                        action
                    );
                }
            }
        }

        private void DispatchProc(IntPtr pData, uint cbData, IntPtr pContext)
        {
            try {
                var recv = Marshal.PtrToStructure<SimConnectRecv>(pData);
                switch((SimConnectRecvId)recv.dwID) {
                    case SimConnectRecvId.Quit:
                        QuitReceived = true;
                        break;
                    case SimConnectRecvId.SimObjectData:
                        DispatchSimObjectData(pData, cbData);
                        break;
                    case SimConnectRecvId.ClientData:
                        DispatchClientData(pData, cbData);
                        break;
                }
            } catch {
                ;
            }
        }

        private void DispatchSimObjectData(IntPtr pData, uint cbData)
        {
            var simObjectData = Marshal.PtrToStructure<SimConnectRecvSimObjectData>(pData);
            var dataOffset = Marshal.OffsetOf(typeof(SimConnectRecvSimObjectData), nameof(SimConnectRecvSimObjectData.dwData)).ToInt32();
            var dataBytesAvailable = Math.Max(0, (int)cbData - dataOffset);

            if(dataBytesAvailable >= sizeof(double)) {
                var data = new byte[sizeof(double)];
                Marshal.Copy(IntPtr.Add(pData, dataOffset), data, 0, data.Length);
                SimObjectDataReceived?.Invoke(
                    this,
                    new SimConnectSimObjectDataReceivedEventArgs(simObjectData.dwDefineID, BitConverter.ToDouble(data, 0))
                );
            }
        }

        private void DispatchClientData(IntPtr pData, uint cbData)
        {
            var clientData = Marshal.PtrToStructure<SimConnectRecvClientData>(pData);
            var dataOffset = Marshal.OffsetOf(typeof(SimConnectRecvClientData), nameof(SimConnectRecvClientData.dwData)).ToInt32();
            var dataBytesAvailable = Math.Max(0, (int)cbData - dataOffset);
            var dataBytesToCopy = dataBytesAvailable;

            if(dataBytesToCopy > 0) {
                var data = new byte[dataBytesToCopy];
                Marshal.Copy(IntPtr.Add(pData, dataOffset), data, 0, dataBytesToCopy);
                ClientDataReceived?.Invoke(
                    this,
                    new SimConnectClientDataReceivedEventArgs(clientData.dwDefineID, data)
                );
            }
        }

        private static void Check(int hResult, string action)
        {
            if(hResult != 0) {
                var location = _SimConnectLibraryPath == null
                    ? ""
                    : $" using '{_SimConnectLibraryPath}'";
                throw new InvalidOperationException($"Could not {action}{location}, HRESULT 0x{(uint)hResult:X8}");
            }
        }

        private enum SimConnectRecvId : uint
        {
            Quit = 3,
            SimObjectData = 8,
            ClientData = 16,
        }

        private enum SimConnectClientDataPeriod : uint
        {
            Once = 1,
            OnSet = 5,
        }

        [Flags]
        private enum SimConnectClientDataRequestFlags : uint
        {
            Default = 0,
            Changed = 1,
        }

        private enum SimConnectDataType : uint
        {
            Float64 = 4,
        }

        private enum SimConnectDataSetFlags : uint
        {
            Default = 0,
        }

        private enum SimConnectPeriod : uint
        {
            Once = 1,
        }

        [Flags]
        private enum SimConnectDataRequestFlags : uint
        {
            Default = 0,
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SimConnectRecv
        {
            public uint dwSize;
            public uint dwVersion;
            public uint dwID;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SimConnectRecvClientData
        {
            public uint dwSize;
            public uint dwVersion;
            public uint dwID;
            public uint dwRequestID;
            public uint dwObjectID;
            public uint dwDefineID;
            public uint dwFlags;
            public uint dwentrynumber;
            public uint dwoutof;
            public uint dwDefineCount;
            public uint dwData;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SimConnectRecvSimObjectData
        {
            public uint dwSize;
            public uint dwVersion;
            public uint dwID;
            public uint dwRequestID;
            public uint dwObjectID;
            public uint dwDefineID;
            public uint dwFlags;
            public uint dwentrynumber;
            public uint dwoutof;
            public uint dwDefineCount;
            public uint dwData;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void SimConnectDispatchProc(IntPtr pData, uint cbData, IntPtr pContext);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string lpFileName);

        [DllImport("SimConnect.dll", CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        private static extern int SimConnect_Open(
            out IntPtr phSimConnect,
            string szName,
            IntPtr hWnd,
            uint UserEventWin32,
            IntPtr hEventHandle,
            uint ConfigIndex
        );

        [DllImport("SimConnect.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int SimConnect_Close(IntPtr hSimConnect);

        [DllImport("SimConnect.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int SimConnect_CallDispatch(
            IntPtr hSimConnect,
            SimConnectDispatchProc pfcnDispatch,
            IntPtr pContext
        );

        [DllImport("SimConnect.dll", CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        private static extern int SimConnect_MapClientDataNameToID(
            IntPtr hSimConnect,
            string szClientDataName,
            uint ClientDataID
        );

        [DllImport("SimConnect.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int SimConnect_AddToClientDataDefinition(
            IntPtr hSimConnect,
            uint DefineID,
            uint dwOffset,
            uint dwSizeOrType,
            float fEpsilon,
            uint DatumID
        );

        [DllImport("SimConnect.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int SimConnect_RequestClientData(
            IntPtr hSimConnect,
            uint ClientDataID,
            uint RequestID,
            uint DefineID,
            SimConnectClientDataPeriod Period,
            SimConnectClientDataRequestFlags Flags,
            uint origin,
            uint interval,
            uint limit
        );

        [DllImport("SimConnect.dll", CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        private static extern int SimConnect_AddToDataDefinition(
            IntPtr hSimConnect,
            uint DefineID,
            string DatumName,
            string UnitsName,
            SimConnectDataType DatumType,
            float fEpsilon,
            uint DatumID
        );

        [DllImport("SimConnect.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int SimConnect_SetDataOnSimObject(
            IntPtr hSimConnect,
            uint DefineID,
            uint ObjectID,
            SimConnectDataSetFlags Flags,
            uint ArrayCount,
            int cbUnitSize,
            ref double pDataSet
        );

        [DllImport("SimConnect.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int SimConnect_RequestDataOnSimObject(
            IntPtr hSimConnect,
            uint RequestID,
            uint DefineID,
            uint ObjectID,
            SimConnectPeriod Period,
            SimConnectDataRequestFlags Flags,
            uint origin,
            uint interval,
            uint limit
        );
    }
}
