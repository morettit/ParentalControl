using System.Globalization;
using System.Windows;

namespace ParentalControl.UI.WPF.Localization;

public static class UiStrings
{
    private static readonly Dictionary<string, Dictionary<string, string>>
        Translations = new(StringComparer.OrdinalIgnoreCase)
        {
            ["it-IT"] = new()
            {
                ["AppTitle"] = "ParentalControl",
                ["AppSubtitle"] = "Protezione e manutenzione del dispositivo",
                ["Refresh"] = "Aggiorna",
                ["InstallTask"] = "Installa task",
                ["RemoveTask"] = "Rimuovi task",
                ["Navigation"] = "NAVIGAZIONE",
                ["Dashboard"] = "Panoramica",
                ["Protection"] = "Protezione",
                ["Settings"] = "Impostazioni",
                ["Database"] = "Database",
                ["History"] = "Cronologia",
                ["StatusProtectionActive"] = "Protezione attiva",
                ["StatusProtectionDescription"] = "Controlla lo stato, aggiorna i domini e verifica il database prima di fare modifiche.",
                ["TaskStatus"] = "Task schedulato",
                ["TrackingStatus"] = "Tracking",
                ["DatabaseStatus"] = "Database",
                ["HostsStatus"] = "Hosts",
                ["QuickActions"] = "Azioni rapide",
                ["IntegrityCheck"] = "Verifica integrità",
                ["BackupDatabase"] = "Backup database",
                ["RepairDatabase"] = "Ripara database",
                ["ResetDatabase"] = "Reset database",
                ["Language"] = "Lingua",
                ["NoErrors"] = "Nessun errore rilevato",
                ["StatusFooter"] = "Amministrazione locale - le modifiche Windows richiedono elevazione"
            },
            ["en-US"] = new()
            {
                ["AppTitle"] = "ParentalControl",
                ["AppSubtitle"] = "Device protection and maintenance",
                ["Refresh"] = "Refresh",
                ["InstallTask"] = "Install task",
                ["RemoveTask"] = "Remove task",
                ["Navigation"] = "NAVIGATION",
                ["Dashboard"] = "Dashboard",
                ["Protection"] = "Protection",
                ["Settings"] = "Settings",
                ["Database"] = "Database",
                ["History"] = "History",
                ["StatusProtectionActive"] = "Protection active",
                ["StatusProtectionDescription"] = "Review status, update domains and verify the database before making changes.",
                ["TaskStatus"] = "Scheduled task",
                ["TrackingStatus"] = "Tracking",
                ["DatabaseStatus"] = "Database",
                ["HostsStatus"] = "Hosts",
                ["QuickActions"] = "Quick actions",
                ["IntegrityCheck"] = "Integrity check",
                ["BackupDatabase"] = "Database backup",
                ["RepairDatabase"] = "Repair database",
                ["ResetDatabase"] = "Reset database",
                ["Language"] = "Language",
                ["NoErrors"] = "No errors found",
                ["StatusFooter"] = "Local administration - Windows changes require elevation"
            },
            ["es-ES"] = new()
            {
                ["AppTitle"] = "ParentalControl",
                ["AppSubtitle"] = "Protección y mantenimiento del dispositivo",
                ["Refresh"] = "Actualizar",
                ["InstallTask"] = "Instalar tarea",
                ["RemoveTask"] = "Eliminar tarea",
                ["Navigation"] = "NAVEGACIÓN",
                ["Dashboard"] = "Panel",
                ["Protection"] = "Protección",
                ["Settings"] = "Configuración",
                ["Database"] = "Base de datos",
                ["History"] = "Historial",
                ["StatusProtectionActive"] = "Protección activa",
                ["StatusProtectionDescription"] = "Revisa el estado, actualiza los dominios y verifica la base antes de modificar.",
                ["TaskStatus"] = "Tarea programada",
                ["TrackingStatus"] = "Seguimiento",
                ["DatabaseStatus"] = "Base de datos",
                ["HostsStatus"] = "Hosts",
                ["QuickActions"] = "Acciones rápidas",
                ["IntegrityCheck"] = "Comprobar integridad",
                ["BackupDatabase"] = "Copia de seguridad",
                ["RepairDatabase"] = "Reparar base",
                ["ResetDatabase"] = "Restablecer base",
                ["Language"] = "Idioma",
                ["NoErrors"] = "No se encontraron errores",
                ["StatusFooter"] = "Administración local - los cambios de Windows requieren elevación"
            },
            ["fr-FR"] = new()
            {
                ["AppTitle"] = "ParentalControl",
                ["AppSubtitle"] = "Protection et maintenance de l'appareil",
                ["Refresh"] = "Actualiser",
                ["InstallTask"] = "Installer la tâche",
                ["RemoveTask"] = "Supprimer la tâche",
                ["Navigation"] = "NAVIGATION",
                ["Dashboard"] = "Tableau de bord",
                ["Protection"] = "Protection",
                ["Settings"] = "Paramètres",
                ["Database"] = "Base de données",
                ["History"] = "Historique",
                ["StatusProtectionActive"] = "Protection active",
                ["StatusProtectionDescription"] = "Contrôlez l'état, mettez à jour les domaines et vérifiez la base avant toute modification.",
                ["TaskStatus"] = "Tâche planifiée",
                ["TrackingStatus"] = "Suivi",
                ["DatabaseStatus"] = "Base de données",
                ["HostsStatus"] = "Hosts",
                ["QuickActions"] = "Actions rapides",
                ["IntegrityCheck"] = "Vérifier l'intégrité",
                ["BackupDatabase"] = "Sauvegarder",
                ["RepairDatabase"] = "Réparer la base",
                ["ResetDatabase"] = "Réinitialiser",
                ["Language"] = "Langue",
                ["NoErrors"] = "Aucune erreur détectée",
                ["StatusFooter"] = "Administration locale - les modifications Windows exigent une élévation"
            }
        };

    public static IReadOnlyCollection<string> SupportedCultures =>
        ["it-IT", "en-US", "es-ES", "fr-FR"];

    public static string NormalizeCulture(string? culture)
    {
        if (string.IsNullOrWhiteSpace(culture))
        {
            return "it-IT";
        }
        return SupportedCultures.FirstOrDefault(
            supported => supported.Equals(
                culture.Trim(),
                StringComparison.OrdinalIgnoreCase))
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
