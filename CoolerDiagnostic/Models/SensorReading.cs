// =============================================================
//  Models/SensorReading.cs
// =============================================================

using System;

namespace CoolerDiagnostic.Models
{
    public enum ProviderType
    {
        HwInfo,
        LibreHardware,
        Oem,
        Acpi,
        Unknown
    }

    public enum SensorQuality
    {
        Good,       // valor confiável
        Estimated,  // inferido / interpolado
        Invalid,    // fora de range (ex: 0 RPM com fan girando)
        Unavailable // provider não disponível
    }

    public enum FanType
    {
        Cpu,
        Gpu,
        Aux,
        System,
        Unknown
    }

    public enum SensorType
    {
        Fan,
        Temperature,
        Voltage,
        Clock,
        Load,
        Power,
        Other
    }

    public class SensorReading
    {
        public string Name { get; set; }
        public double Value { get; set; }
        public double ValueMin { get; set; }
        public double ValueMax { get; set; }
        public string Unit { get; set; }
        public DateTime Timestamp { get; set; }
        public ProviderType Provider { get; set; }
        public SensorQuality Quality { get; set; }
        public SensorType Type { get; set; }
        public bool IsEstimated { get; set; }

        // Fan-specific
        public FanType FanType { get; set; } = FanType.Unknown;

        public static SensorReading Unavailable(string name, ProviderType provider) =>
            new SensorReading
            {
                Name = name,
                Value = 0,
                Unit = "",
                Timestamp = DateTime.Now,
                Provider = provider,
                Quality = SensorQuality.Unavailable
            };

        public override string ToString() =>
            $"[{Provider,-13}][{Quality,-11}] {Name,-32} = {Value,8:F1} {Unit}";
    }
}
