using System;
using System.Threading.Tasks;
using Asteria.Core.Models;

namespace Asteria.Core.Interfaces
{
    /// <summary>
    /// Reads and writes application settings.
    /// </summary>
    public interface ISettingsService
    {
        AppSettings Settings { get; }
        /// <summary>True если это первый запуск (настройки не были заданы).</summary>
        bool IsFirstRun { get; }
        /// <summary>Raised after settings are successfully persisted.</summary>
        event EventHandler? SettingsSaved;
        void Load();
        Task LoadAsync();
        void Save();
        Task SaveAsync();
        void Reset();
    }
}
