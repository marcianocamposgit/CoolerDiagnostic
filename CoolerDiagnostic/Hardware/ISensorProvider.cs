// =============================================================
//  Hardware/ISensorProvider.cs
// =============================================================

using CoolerDiagnostic.Models;
using System.Collections.Generic;

namespace CoolerDiagnostic.Hardware
{
    public interface ISensorProvider
    {
        ProviderType ProviderType { get; }

        /// <summary>Verifica se o provider está disponível e operacional.</summary>
        bool IsAvailable();

        /// <summary>Retorna todos os sensores disponíveis.</summary>
        IEnumerable<SensorReading> ReadAll();

        /// <summary>Busca sensor por label (case-insensitive, substring).</summary>
        SensorReading GetSensor(string label);

        /// <summary>Retorna todos os fans.</summary>
        IEnumerable<SensorReading> GetFans();

        /// <summary>Retorna fan por tipo (CPU, GPU, etc).</summary>
        SensorReading GetFan(FanType fanType);

        /// <summary>Retorna todas as temperaturas.</summary>
        IEnumerable<SensorReading> GetTemperatures();

        /// <summary>Libera recursos do provider.</summary>
        void Dispose();
    }
}
