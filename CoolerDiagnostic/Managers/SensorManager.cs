// =============================================================
//  Managers/SensorManager.cs
//  Orquestra os providers em cadeia de fallback:
//    HwInfo → LibreHardware → Oem → Acpi
//
//  O SensorManager não conhece HWiNFO, LibreHardware,
//  WinRing0 ou qualquer detalhe de implementação.
//  Só conhece ISensorProvider.
// =============================================================

using CoolerDiagnostic.Hardware;
using CoolerDiagnostic.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CoolerDiagnostic.Managers
{
    public class SensorManager : IDisposable
    {
        // Cadeia de fallback — ordem importa
        private readonly List<ISensorProvider> _providers;
        private bool _disposed;

        public SensorManager()
        {
            _providers = new List<ISensorProvider>
            {
                new HwInfoProvider(),
                new LibreHardwareProvider(),
                // new OemProvider(),   // adicione quando implementar
                // new AcpiProvider(),  // adicione quando implementar
            };
        }

        // Injeção de providers (para testes unitários ou extensão)
        public SensorManager(IEnumerable<ISensorProvider> providers)
        {
            _providers = new List<ISensorProvider>(providers);
        }

        // ── Retorna qual provider está ativo no momento
        public ProviderType ActiveProvider
        {
            get
            {
                var p = _providers.FirstOrDefault(p => p.IsAvailable());
                return p?.ProviderType ?? ProviderType.Unknown;
            }
        }

        // ── Retorna todos os sensores do primeiro provider disponível
        public IEnumerable<SensorReading> ReadAll()
        {
            foreach (var provider in _providers)
            {
                if (!provider.IsAvailable()) continue;

                var readings = provider.ReadAll().ToList();
                if (readings.Any()) return readings;
            }

            return Enumerable.Empty<SensorReading>();
        }

        // ── Busca um sensor por label percorrendo a cadeia
        public SensorReading GetSensor(string label)
        {
            foreach (var provider in _providers)
            {
                if (!provider.IsAvailable()) continue;

                var sensor = provider.GetSensor(label);
                if (sensor != null && sensor.Quality != SensorQuality.Unavailable)
                    return sensor;
            }

            return null;
        }

        // ── Retorna todos os fans com Quality != Invalid
        public IEnumerable<SensorReading> GetFans()
        {
            foreach (var provider in _providers)
            {
                if (!provider.IsAvailable()) continue;

                var fans = provider.GetFans()
                                   .Where(f => f.Quality != SensorQuality.Unavailable)
                                   .ToList();
                if (fans.Any()) return fans;
            }

            return Enumerable.Empty<SensorReading>();
        }

        // ── Busca fan por tipo percorrendo a cadeia
        public SensorReading GetFan(FanType fanType)
        {
            foreach (var provider in _providers)
            {
                if (!provider.IsAvailable()) continue;

                var fan = provider.GetFan(fanType);
                if (fan != null && fan.Quality == SensorQuality.Good)
                    return fan;
            }

            // Nenhum provider tem esse fan com qualidade boa
            return SensorReading.Unavailable($"{fanType} Fan", ProviderType.Unknown);
        }

        // ── Retorna temperaturas (só qualidade Good ou Estimated)
        public IEnumerable<SensorReading> GetTemperatures()
        {
            foreach (var provider in _providers)
            {
                if (!provider.IsAvailable()) continue;

                var temps = provider.GetTemperatures()
                                    .Where(t => t.Quality == SensorQuality.Good ||
                                                t.Quality == SensorQuality.Estimated)
                                    .ToList();
                if (temps.Any()) return temps;
            }

            return Enumerable.Empty<SensorReading>();
        }

        // ── Status de todos os providers (diagnóstico)
        public IEnumerable<(ProviderType Provider, bool Available)> GetProviderStatus()
        {
            return _providers.Select(p => (p.ProviderType, p.IsAvailable()));
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                foreach (var p in _providers)
                    p.Dispose();
                _disposed = true;
            }
        }
    }
}
