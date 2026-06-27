// =============================================================
//  Managers/ThermalAnalyzer.cs
//  Análise térmica com:
//    - dT/dt  (taxa de variação de temperatura)
//    - Slope  (tendência: aquecendo / estabilizando / esfriando)
//    - Plateau Detection
//    - Heating Rate / Cooling Rate
//    - Fan Response Time (lag entre spike de temp e resposta do fan)
// =============================================================

using CoolerDiagnostic.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CoolerDiagnostic.Managers
{
    public enum ThermalTrend
    {
        Heating,      // dT/dt > +threshold
        Cooling,      // dT/dt < -threshold
        Plateau,      // |dT/dt| <= threshold
        Unknown
    }

    public class ThermalSample
    {
        public DateTime Timestamp { get; set; }
        public double Temperature { get; set; }   // °C
        public double FanRpm { get; set; }
        public SensorQuality TempQuality { get; set; }
        public SensorQuality FanQuality { get; set; }
    }

    public class ThermalSnapshot
    {
        public DateTime Timestamp { get; set; }
        public double Temperature { get; set; }
        public double FanRpm { get; set; }
        public double DeltaTPerSecond { get; set; }   // °C/s
        public ThermalTrend Trend { get; set; }
        public bool IsOnPlateau { get; set; }
        public double HeatingRate { get; set; }   // °C/s durante aquecimento
        public double CoolingRate { get; set; }   // °C/s durante resfriamento
        public TimeSpan? FanResponseTime { get; set; }   // lag fan vs temp
        public string TrendLabel =>
            Trend == ThermalTrend.Heating ? $"↑ Aquecendo  (+{DeltaTPerSecond:F2} °C/s)" :
            Trend == ThermalTrend.Cooling ? $"↓ Esfriando  ({DeltaTPerSecond:F2} °C/s)" :
            Trend == ThermalTrend.Plateau ? $"─ Plateau    ({Temperature:F1} °C)" :
                                             "? Desconhecido";
    }

    public class ThermalAnalyzer
    {
        // Janela de histórico de amostras
        private readonly Queue<ThermalSample> _history = new Queue<ThermalSample>();
        private readonly int _maxSamples;
        private readonly double _plateauThreshold;    // °C/s abaixo = plateau
        private readonly double _fanResponseWindow;   // segundos para detectar resposta do fan

        // Rastreamento de fan response time
        private DateTime? _tempSpikeTime;
        private double? _fanRpmAtSpike;
        private bool _waitingFanResponse;

        public ThermalAnalyzer(
            int maxSamples = 120,   // 2 min a 1 amostra/s
            double plateauThreshold = 0.15,  // °C/s
            double fanResponseWindow = 30.0)  // segundos
        {
            _maxSamples = maxSamples;
            _plateauThreshold = plateauThreshold;
            _fanResponseWindow = fanResponseWindow;
        }

        // ── Adiciona uma nova amostra ao histórico
        public ThermalSnapshot AddSample(SensorReading tempReading, SensorReading fanReading)
        {
            var sample = new ThermalSample
            {
                Timestamp = DateTime.Now,
                Temperature = tempReading?.Quality == SensorQuality.Good ? tempReading.Value : double.NaN,
                FanRpm = fanReading?.Quality == SensorQuality.Good ? fanReading.Value : double.NaN,
                TempQuality = tempReading?.Quality ?? SensorQuality.Unavailable,
                FanQuality = fanReading?.Quality ?? SensorQuality.Unavailable,
            };

            _history.Enqueue(sample);
            while (_history.Count > _maxSamples)
                _history.Dequeue();

            return Analyze(sample);
        }

        // ── Análise completa sobre o histórico atual
        private ThermalSnapshot Analyze(ThermalSample latest)
        {
            var samples = _history.Where(s => !double.IsNaN(s.Temperature)).ToList();

            double dTdt = ComputeDeltaT(samples);
            var trend = ClassifyTrend(dTdt);
            bool isOnPlateau = trend == ThermalTrend.Plateau;
            double heatingRate = ComputeRateForTrend(samples, ThermalTrend.Heating);
            double coolingRate = ComputeRateForTrend(samples, ThermalTrend.Cooling);
            var responseTime = TrackFanResponse(latest, dTdt);

            return new ThermalSnapshot
            {
                Timestamp = latest.Timestamp,
                Temperature = latest.Temperature,
                FanRpm = latest.FanRpm,
                DeltaTPerSecond = dTdt,
                Trend = trend,
                IsOnPlateau = isOnPlateau,
                HeatingRate = heatingRate,
                CoolingRate = coolingRate,
                FanResponseTime = responseTime,
            };
        }

        // dT/dt calculado por regressão linear sobre a janela recente (últimas 10 amostras)
        private double ComputeDeltaT(List<ThermalSample> samples)
        {
            if (samples.Count < 2) return 0;

            var window = samples.TakeLast(10).ToList();
            if (window.Count < 2) return 0;

            // Regressão linear simples: slope = Σ(xi - x̄)(yi - ȳ) / Σ(xi - x̄)²
            double t0 = window[0].Timestamp.Ticks / (double)TimeSpan.TicksPerSecond;
            var xs = window.Select(s => s.Timestamp.Ticks / (double)TimeSpan.TicksPerSecond - t0).ToArray();
            var ys = window.Select(s => s.Temperature).ToArray();
            double xMean = xs.Average();
            double yMean = ys.Average();

            double num = xs.Zip(ys, (x, y) => (x - xMean) * (y - yMean)).Sum();
            double den = xs.Select(x => (x - xMean) * (x - xMean)).Sum();

            return den < 1e-10 ? 0 : num / den;  // °C/s
        }

        private ThermalTrend ClassifyTrend(double dTdt)
        {
            if (dTdt > _plateauThreshold) return ThermalTrend.Heating;
            if (dTdt < -_plateauThreshold) return ThermalTrend.Cooling;
            return ThermalTrend.Plateau;
        }

        // Calcula a taxa média somente durante amostras com aquecimento ou resfriamento
        private double ComputeRateForTrend(List<ThermalSample> samples, ThermalTrend targetTrend)
        {
            if (samples.Count < 3) return 0;

            var deltas = new List<double>();
            for (int i = 1; i < samples.Count; i++)
            {
                double dt = (samples[i].Timestamp - samples[i - 1].Timestamp).TotalSeconds;
                if (dt < 0.01) continue;
                double dT = samples[i].Temperature - samples[i - 1].Temperature;
                double rate = dT / dt;

                bool matches =
                    targetTrend == ThermalTrend.Heating && rate > _plateauThreshold ||
                    targetTrend == ThermalTrend.Cooling && rate < -_plateauThreshold;

                if (matches) deltas.Add(Math.Abs(rate));
            }

            return deltas.Any() ? deltas.Average() : 0;
        }

        // Detecta quanto tempo o fan levou para responder após um spike de temperatura
        private TimeSpan? TrackFanResponse(ThermalSample latest, double dTdt)
        {
            double fanDelta = 200; // RPM mínimo de variação para considerar "fan respondeu"

            // Detecta início de spike de temperatura
            if (!_waitingFanResponse && dTdt > _plateauThreshold * 3)
            {
                _tempSpikeTime = latest.Timestamp;
                _fanRpmAtSpike = latest.FanRpm;
                _waitingFanResponse = true;
            }

            if (_waitingFanResponse && _tempSpikeTime.HasValue && _fanRpmAtSpike.HasValue)
            {
                double elapsed = (latest.Timestamp - _tempSpikeTime.Value).TotalSeconds;

                // Fan respondeu?
                if (!double.IsNaN(latest.FanRpm) &&
                    latest.FanRpm > _fanRpmAtSpike.Value + fanDelta)
                {
                    var responseTime = latest.Timestamp - _tempSpikeTime.Value;
                    _waitingFanResponse = false;
                    _tempSpikeTime = null;
                    _fanRpmAtSpike = null;
                    return responseTime;
                }

                // Timeout: fan não respondeu na janela esperada
                if (elapsed > _fanResponseWindow)
                {
                    _waitingFanResponse = false;
                    _tempSpikeTime = null;
                    _fanRpmAtSpike = null;
                }
            }

            return null;
        }

        // ── Relatório resumido do histórico completo
        public ThermalReport GenerateReport()
        {
            var valid = _history.Where(s => !double.IsNaN(s.Temperature)).ToList();
            if (!valid.Any()) return new ThermalReport { IsValid = false };

            var fanValid = valid.Where(s => !double.IsNaN(s.FanRpm)).ToList();

            return new ThermalReport
            {
                IsValid = true,
                SampleCount = valid.Count,
                DurationSec = (valid.Last().Timestamp - valid.First().Timestamp).TotalSeconds,
                TempMin = valid.Min(s => s.Temperature),
                TempMax = valid.Max(s => s.Temperature),
                TempAvg = valid.Average(s => s.Temperature),
                FanRpmMin = fanValid.Any() ? fanValid.Min(s => s.FanRpm) : 0,
                FanRpmMax = fanValid.Any() ? fanValid.Max(s => s.FanRpm) : 0,
                FanRpmAvg = fanValid.Any() ? fanValid.Average(s => s.FanRpm) : 0,
                HeatingRate = ComputeRateForTrend(valid, ThermalTrend.Heating),
                CoolingRate = ComputeRateForTrend(valid, ThermalTrend.Cooling),
            };
        }

        public void Clear() => _history.Clear();
    }

    public class ThermalReport
    {
        public bool IsValid { get; set; }
        public int SampleCount { get; set; }
        public double DurationSec { get; set; }
        public double TempMin { get; set; }
        public double TempMax { get; set; }
        public double TempAvg { get; set; }
        public double FanRpmMin { get; set; }
        public double FanRpmMax { get; set; }
        public double FanRpmAvg { get; set; }
        public double HeatingRate { get; set; }   // °C/s médio de aquecimento
        public double CoolingRate { get; set; }   // °C/s médio de resfriamento

        public override string ToString() => !IsValid ? "Relatório inválido (sem dados)" :
            $"Amostras: {SampleCount} | Duração: {DurationSec:F0}s\n" +
            $"Temperatura: {TempMin:F1}–{TempMax:F1} °C (média {TempAvg:F1} °C)\n" +
            $"Fan RPM:     {FanRpmMin:F0}–{FanRpmMax:F0} RPM (média {FanRpmAvg:F0})\n" +
            $"Heating rate: {HeatingRate:F3} °C/s | Cooling rate: {CoolingRate:F3} °C/s";
    }
}
