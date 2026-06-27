using CoolerDiagnostic.Models;
using LibreHardwareMonitor.Hardware;
using System;
using System.Collections.Generic;
using System.Linq;
using LHMSensorType = LibreHardwareMonitor.Hardware.SensorType;
using ModelSensorType = CoolerDiagnostic.Models.SensorType;

namespace CoolerDiagnostic.Hardware
{
    public class LibreHardwareProvider : ISensorProvider, IDisposable
    {
        private Computer _computer;
        private bool _initialized;
        private bool _disposed;

        public ProviderType ProviderType => ProviderType.LibreHardware;

        public bool IsAvailable()
        {
            if (_initialized) return true;
            try
            {
                _computer = new Computer
                {
                    IsCpuEnabled = true,
                    IsMotherboardEnabled = true,
                    IsGpuEnabled = true,
                    IsControllerEnabled = true,
                    IsMemoryEnabled = false,
                    IsStorageEnabled = false,
                    IsNetworkEnabled = false,
                    IsBatteryEnabled = false,
                };
                _computer.Open();
                _initialized = true;
                return true;
            }
            catch { return false; }
        }

        public IEnumerable<SensorReading> ReadAll()
        {
            if (!IsAvailable()) return Enumerable.Empty<SensorReading>();
            var result = new List<SensorReading>();
            foreach (var hw in _computer.Hardware)
            {
                hw.Update();
                result.AddRange(ExtractSensors(hw));
                foreach (var sub in hw.SubHardware)
                {
                    sub.Update();
                    result.AddRange(ExtractSensors(sub));
                }
            }
            return result;
        }

        public SensorReading GetSensor(string label) =>
            ReadAll().FirstOrDefault(s =>
                s.Name.IndexOf(label, StringComparison.OrdinalIgnoreCase) >= 0);

        public IEnumerable<SensorReading> GetFans() =>
            ReadAll().Where(s => s.Type == ModelSensorType.Fan);

        public SensorReading GetFan(FanType fanType) =>
            GetFans().FirstOrDefault(s => s.FanType == fanType);

        public IEnumerable<SensorReading> GetTemperatures() =>
            ReadAll().Where(s => s.Type == ModelSensorType.Temperature);

        private IEnumerable<SensorReading> ExtractSensors(IHardware hw)
        {
            foreach (var s in hw.Sensors)
            {
                if (!s.Value.HasValue) continue;
                var type = MapType(s.SensorType);
                var fanType = type == ModelSensorType.Fan ? InferFanType(s.Name) : FanType.Unknown;
                var quality = AssessQuality(s, type);
                yield return new SensorReading
                {
                    Name = s.Name,
                    Value = s.Value.Value,
                    ValueMin = s.Min ?? 0,
                    ValueMax = s.Max ?? 0,
                    Unit = GetUnit(s.SensorType),
                    Timestamp = DateTime.Now,
                    Provider = ProviderType.LibreHardware,
                    Type = type,
                    FanType = fanType,
                    Quality = quality,
                    IsEstimated = false,
                };
            }
        }

        private static ModelSensorType MapType(LHMSensorType t) => t switch
        {
            LHMSensorType.Fan => ModelSensorType.Fan,
            LHMSensorType.Temperature => ModelSensorType.Temperature,
            LHMSensorType.Voltage => ModelSensorType.Voltage,
            LHMSensorType.Clock => ModelSensorType.Clock,
            LHMSensorType.Load => ModelSensorType.Load,
            LHMSensorType.Power => ModelSensorType.Power,
            _ => ModelSensorType.Other,
        };

        private static string GetUnit(LHMSensorType t) => t switch
        {
            LHMSensorType.Temperature => "°C",
            LHMSensorType.Fan => "RPM",
            LHMSensorType.Voltage => "V",
            LHMSensorType.Load => "%",
            LHMSensorType.Clock => "MHz",
            LHMSensorType.Power => "W",
            _ => "",
        };

        private static FanType InferFanType(string label)
        {
            if (string.IsNullOrEmpty(label)) return FanType.Unknown;
            var l = label.ToUpperInvariant();
            if (l.Contains("CPU")) return FanType.Cpu;
            if (l.Contains("GPU")) return FanType.Gpu;
            if (l.Contains("AUX")) return FanType.Aux;
            if (l.Contains("SYS") || l.Contains("SYSTEM")) return FanType.System;
            return FanType.Unknown;
        }

        private static SensorQuality AssessQuality(ISensor s, ModelSensorType type)
        {
            if (!s.Value.HasValue) return SensorQuality.Unavailable;
            if (type == ModelSensorType.Fan)
            {
                if (s.Value == 0 && s.Max > 100) return SensorQuality.Invalid;
                if (s.Value > 20_000) return SensorQuality.Invalid;
            }
            if (type == ModelSensorType.Temperature)
            {
                if (s.Value < 0 || s.Value > 125) return SensorQuality.Invalid;
            }
            return SensorQuality.Good;
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                if (_initialized) _computer?.Close();
                _disposed = true;
            }
        }
    }
}