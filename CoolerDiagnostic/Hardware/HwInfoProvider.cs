// =============================================================
//  Hardware/HwInfoProvider.cs
//  Provider HWiNFO64 — implementa ISensorProvider
//  Único lugar que conhece HwInfoSdk internamente.
// =============================================================

using CoolerDiagnostic.HwInfoSdk;
using CoolerDiagnostic.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace CoolerDiagnostic.Hardware
{
    public class HwInfoProvider : ISensorProvider, IDisposable
    {
        private readonly HwInfoSharedMemory _shm = new HwInfoSharedMemory();
        private bool _disposed;

        public ProviderType ProviderType => ProviderType.HwInfo;

        public bool IsAvailable()
        {
            if (!IsProcessRunning())
                return false;

            if (!_shm.IsOpen)
                _shm.Open();

            return _shm.IsOpen;
        }

        public IEnumerable<SensorReading> ReadAll()
        {
            if (!IsAvailable())
                return Enumerable.Empty<SensorReading>();

            var raw = _shm.ReadAll();
            return raw.Select(ToSensorReading);
        }

        public SensorReading GetSensor(string label)
        {
            return ReadAll().FirstOrDefault(s =>
                s.Name.IndexOf(label, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        public IEnumerable<SensorReading> GetFans() =>
            ReadAll().Where(s => s.Type == SensorType.Fan);

        public SensorReading GetFan(FanType fanType) =>
            GetFans().FirstOrDefault(s => s.FanType == fanType);

        public IEnumerable<SensorReading> GetTemperatures() =>
            ReadAll().Where(s => s.Type == SensorType.Temperature);

        // ── Conversão raw → SensorReading tipado ─────────────

        private SensorReading ToSensorReading(RawSensorEntry r)
        {
            var type = MapSensorType(r.ReadingType);
            var fanType = type == SensorType.Fan ? InferFanType(r.Label) : FanType.Unknown;
            var quality = AssessQuality(r, type);

            return new SensorReading
            {
                Name = r.Label,
                Value = r.Value,
                ValueMin = r.ValueMin,
                ValueMax = r.ValueMax,
                Unit = r.Unit,
                Timestamp = DateTime.Now,
                Provider = ProviderType.HwInfo,
                Type = type,
                FanType = fanType,
                Quality = quality,
                IsEstimated = false,
            };
        }

        private static SensorType MapSensorType(HWiNFO_READING_TYPE t) => t switch
        {
            HWiNFO_READING_TYPE.TEMP => SensorType.Temperature,
            HWiNFO_READING_TYPE.FAN => SensorType.Fan,
            HWiNFO_READING_TYPE.VOLT => SensorType.Voltage,
            HWiNFO_READING_TYPE.CLOCK => SensorType.Clock,
            HWiNFO_READING_TYPE.USAGE => SensorType.Load,
            HWiNFO_READING_TYPE.POWER => SensorType.Power,
            _ => SensorType.Other,
        };

        // Infere FanType pelo label — ajuste os tokens conforme nomenclatura do seu HWiNFO
        private static FanType InferFanType(string label)
        {
            if (string.IsNullOrEmpty(label)) return FanType.Unknown;

            var l = label.ToUpperInvariant();

            if (l.Contains("CPU")) return FanType.Cpu;
            if (l.Contains("GPU")) return FanType.Gpu;
            if (l.Contains("AUX")) return FanType.Aux;
            if (l.Contains("SYS") ||
                l.Contains("SYSTEM")) return FanType.System;

            return FanType.Unknown;
        }

        // Avalia qualidade do reading — detecta o problema 0 RPM inválido
        private static SensorQuality AssessQuality(RawSensorEntry r, SensorType type)
        {
            if (type == SensorType.Fan)
            {
                // Fan reportando 0 com max > 0 historicamente = leitura inválida
                if (r.Value == 0 && r.ValueMax > 100)
                    return SensorQuality.Invalid;

                // RPM absurdo (> 20.000) = spike de leitura
                if (r.Value > 20_000)
                    return SensorQuality.Invalid;
            }

            if (type == SensorType.Temperature)
            {
                // Temperatura negativa ou absurdamente alta
                if (r.Value < 0 || r.Value > 125)
                    return SensorQuality.Invalid;
            }

            return SensorQuality.Good;
        }

        private static bool IsProcessRunning() =>
            Process.GetProcessesByName("HWiNFO64").Length > 0 ||
            Process.GetProcessesByName("HWiNFO32").Length > 0;

        public void Dispose()
        {
            if (!_disposed)
            {
                _shm.Dispose();
                _disposed = true;
            }
        }
    }
}
