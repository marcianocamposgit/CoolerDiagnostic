// =============================================================
//  HwInfoSdk/HwInfoSharedMemory.cs
//  Acesso bruto à Shared Memory do HWiNFO64.
//  Nenhum código fora deste namespace deve conhecer
//  MemoryMappedFile, Marshal, StructLayout ou offsets.
// =============================================================

using System;
using System.Collections.Generic;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;

namespace CoolerDiagnostic.HwInfoSdk
{
    public class RawSensorEntry
    {
        public uint SensorIndex { get; set; }
        public string SensorName { get; set; }
        public string Label { get; set; }
        public string Unit { get; set; }
        public double Value { get; set; }
        public double ValueMin { get; set; }
        public double ValueMax { get; set; }
        public double ValueAvg { get; set; }
        public HWiNFO_READING_TYPE ReadingType { get; set; }
    }

    public class HwInfoSharedMemory : IDisposable
    {
        private const string SHM_NAME = "Global\\HWiNFO_SENS_SM2";
        private const uint SIGNATURE = 0x53695748; // 'HWiS'

        private MemoryMappedFile _mmf;
        private MemoryMappedViewAccessor _view;
        private bool _disposed;
        private bool _open;

        public bool Open()
        {
            try
            {
                _mmf = MemoryMappedFile.OpenExisting(SHM_NAME);
                _view = _mmf.CreateViewAccessor();

                _view.Read(0, out HWiNFO_SHARED_MEM hdr);
                _open = hdr.dwSignature == SIGNATURE;
                return _open;
            }
            catch (System.IO.FileNotFoundException)
            {
                return false;
            }
        }

        public bool IsOpen => _open;

        public List<RawSensorEntry> ReadAll()
        {
            if (!_open)
                throw new InvalidOperationException("Shared memory não está aberta.");

            _view.Read(0, out HWiNFO_SHARED_MEM hdr);

            // 1. Monta dicionário índice → nome do sensor
            var sensorNames = new Dictionary<uint, string>();
            for (uint i = 0; i < hdr.dwNumSensorElements; i++)
            {
                long offset = hdr.dwOffsetOfSensorSection + i * hdr.dwSizeOfSensorElement;
                var s = ReadStruct<HWiNFO_SENSOR>(offset);
                string name = !string.IsNullOrWhiteSpace(s.szSensorNameUser)
                    ? s.szSensorNameUser
                    : s.szSensorNameOrig;
                sensorNames[i] = name ?? $"Sensor#{i}";
            }

            // 2. Lê cada reading
            var result = new List<RawSensorEntry>();
            for (uint i = 0; i < hdr.dwNumReadingElements; i++)
            {
                long offset = hdr.dwOffsetOfReadingSection + i * hdr.dwSizeOfReadingElement;
                var r = ReadStruct<HWiNFO_READING>(offset);

                string label = !string.IsNullOrWhiteSpace(r.szLabelUser)
                    ? r.szLabelUser
                    : r.szLabelOrig;

                sensorNames.TryGetValue(r.dwSensorIndex, out string sensorName);

                result.Add(new RawSensorEntry
                {
                    SensorIndex = r.dwSensorIndex,
                    SensorName = sensorName ?? $"Sensor#{r.dwSensorIndex}",
                    Label = label ?? string.Empty,
                    Unit = r.szUnit ?? string.Empty,
                    Value = r.Value,
                    ValueMin = r.ValueMin,
                    ValueMax = r.ValueMax,
                    ValueAvg = r.ValueAvg,
                    ReadingType = r.tReading,
                });
            }

            return result;
        }

        private T ReadStruct<T>(long offset) where T : struct
        {
            int size = Marshal.SizeOf<T>();
            byte[] buf = new byte[size];
            _view.ReadArray(offset, buf, 0, size);
            var h = GCHandle.Alloc(buf, GCHandleType.Pinned);
            try { return Marshal.PtrToStructure<T>(h.AddrOfPinnedObject()); }
            finally { h.Free(); }
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _view?.Dispose();
                _mmf?.Dispose();
                _disposed = true;
                _open = false;
            }
        }
    }
}
