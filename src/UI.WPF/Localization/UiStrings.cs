using System.Globalization;
using System.Windows;

namespace ParentalControl.UI.WPF.Localization;

public static class UiStrings
{
    private static readonly Dictionary<string, Dictionary<string, string>>
        Translations = new(StringComparer.OrdinalIgnoreCase)
        {
            ["it-IT"] = Common("ParentalControl", "Protezione e manutenzione del dispositivo",
                "Aggiorna", "Installa task", "Rimuovi task", "Lingua", "Nessun errore rilevato",
                "Protezione attiva", "Controlla lo stato, aggiorna i domini e verifica il database prima di modifiche.",
                "Panoramica", "Protezione", "Impostazioni", "Database", "Cronologia",
                "Azioni rapide", "Verifica integrità", "Backup database", "Ripara database", "Reset database",
                "Configurazione del sistema", "Modifica un campo alla volta. I valori vengono validati prima del salvataggio.",
                "Aggiornamento blocklist (minuti)", "Porta DNS", "DNS upstream", "Database SQLite",
                "Directory backup", "Numero backup", "Salva impostazioni"),
            ["en-US"] = Common("ParentalControl", "Device protection and maintenance",
                "Refresh", "Install task", "Remove task", "Language", "No errors found",
                "Protection active", "Review status, update domains and verify the database before making changes.",
                "Dashboard", "Protection", "Settings", "Database", "History",
                "Quick actions", "Integrity check", "Database backup", "Repair database", "Reset database",
                "System configuration", "Change one field at a time. Values are validated before saving.",
                "Blocklist refresh (minutes)", "DNS port", "DNS upstream", "SQLite database",
                "Backup directory", "Backup count", "Save settings"),
            ["es-ES"] = Common("ParentalControl", "Protección y mantenimiento del dispositivo",
                "Actualizar", "Instalar tarea", "Eliminar tarea", "Idioma", "No se encontraron errores",
                "Protección activa", "Revisa el estado, actualiza los dominios y verifica la base antes de modificar.",
                "Panel", "Protección", "Configuración", "Base de datos", "Historial",
                "Acciones rápidas", "Comprobar integridad", "Copia de seguridad", "Reparar base", "Restablecer base",
                "Configuración del sistema", "Modifica un campo a la vez. Los valores se validan antes de guardar.",
                "Actualización de blocklist (minutos)", "Puerto DNS", "DNS upstream", "Base SQLite",
                "Directorio de copia", "Número de copias", "Guardar ajustes"),
            ["fr-FR"] = Common("ParentalControl", "Protection et maintenance de l'appareil",
                "Actualiser", "Installer la tâche", "Supprimer la tâche", "Langue", "Aucune erreur détectée",
                "Protection active", "Contrôlez l'état, mettez à jour les domaines et vérifiez la base avant toute modification.",
                "Tableau de bord", "Protection", "Paramètres", "Base de données", "Historique",
                "Actions rapides", "Vérifier l'intégrité", "Sauvegarder", "Réparer la base", "Réinitialiser",
                "Configuration du système", "Modifiez un champ à la fois. Les valeurs sont validées avant l'enregistrement.",
                "Actualisation des blocklists (minutes)", "Port DNS", "DNS upstream", "Base SQLite",
                "Répertoire de sauvegarde", "Nombre de sauvegardes", "Enregistrer")
        };

    private static Dictionary<string, string> Common(
        string appTitle,
        string appSubtitle,
        string refresh,
        string installTask,
        string removeTask,
        string language,
        string noErrors,
        string statusProtectionActive,
        string statusProtectionDescription,
        string dashboard,
        string protection,
        string settings,
        string database,
        string history,
        string quickActions,
        string integrityCheck,
        string backupDatabase,
        string repairDatabase,
        string resetDatabase,
        string settingsTitle,
        string settingsDescription,
        string refreshBlocklist,
        string dnsPort,
        string dnsUpstream,
        string databaseSqlite,
        string backupDirectory,
        string backupCount,
        string saveSettings)
    {
        return new Dictionary<string, string>
        {
            ["AppTitle"] = appTitle,
            ["AppSubtitle"] = appSubtitle,
            ["Refresh"] = refresh,
            ["InstallTask"] = installTask,
            ["RemoveTask"] = removeTask,
            ["Navigation"] = "NAVIGATION",
            ["Dashboard"] = dashboard,
            ["Protection"] = protection,
            ["Settings"] = settings,
            ["Database"] = database,
            ["History"] = history,
            ["StatusProtectionActive"] = statusProtectionActive,
            ["StatusProtectionDescription"] = statusProtectionDescription,
            ["QuickActions"] = quickActions,
            ["IntegrityCheck"] = integrityCheck,
            ["BackupDatabase"] = backupDatabase,
            ["RepairDatabase"] = repairDatabase,
            ["ResetDatabase"] = resetDatabase,
            ["Language"] = language,
            ["NoErrors"] = noErrors,
            ["SettingsTitle"] = settingsTitle,
            ["SettingsDescription"] = settingsDescription,
            ["RefreshBlocklist"] = refreshBlocklist,
            ["DnsPort"] = dnsPort,
            ["DnsUpstream"] = dnsUpstream,
            ["DatabaseSqlite"] = databaseSqlite,
            ["BackupDirectory"] = backupDirectory,
            ["BackupCount"] = backupCount,
            ["SaveSettings"] = saveSettings
        };
    }

    public static IReadOnlyCollection<string> SupportedCultures =>
        ["it-IT", "en-US", "es-ES", "fr-FR"];

    public static string NormalizeCulture(string? culture)
    {
        if (string.IsNullOrWhiteSpace(culture))
        {
            return "it-IT";
        }
        return SupportedCultures.FirstOrDefault(
            supported => supported.Equals(culture.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? "it-IT";
    }

    public static void Apply(string culture)
    {
        var normalized = NormalizeCulture(culture);
        var cultureInfo = CultureInfo.GetCultureInfo(normalized);
        CultureInfo.CurrentCulture = cultureInfo;
        CultureInfo.CurrentUICulture = cultureInfo;

        if (Application.Current is not null)
        {
            foreach (var entry in Translations[normalized])
            {
                Application.Current.Resources[entry.Key] = entry.Value;
            }
        }
    }

    public static string Get(string key)
    {
        var culture = NormalizeCulture(CultureInfo.CurrentUICulture.Name);
        return Translations[culture].TryGetValue(key, out var value)
            ? value
            : key;
    }
}
