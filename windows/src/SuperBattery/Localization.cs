using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SuperBattery
{
    /// <summary>English / French strings. The Windows display language is used unless the user picked one in the menu.</summary>
    internal static class L
    {
        /// <summary>Effective language: "en" or "fr".</summary>
        public static string Lang { get; private set; } = "en";

        public static bool IsSystemFrench =>
            string.Equals(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, "fr", StringComparison.OrdinalIgnoreCase);

        public static void Apply(string setting)
        {
            if (setting == "fr" || setting == "en") Lang = setting;
            else Lang = IsSystemFrench ? "fr" : "en";
        }

        public static CultureInfo Culture => CultureInfo.GetCultureInfo(Lang == "fr" ? "fr-FR" : "en-US");

        public static string T(string key, params object[] args)
        {
            var table = Lang == "fr" ? Fr : En;
            if (!table.TryGetValue(key, out var s) && !En.TryGetValue(key, out s)) s = key;
            return args.Length == 0 ? s : string.Format(Culture, s, args);
        }

        /// <summary>Both tables must define the same keys (checked by --selftest in CI).</summary>
        public static bool TablesMatch() => En.Keys.OrderBy(k => k).SequenceEqual(Fr.Keys.OrderBy(k => k));

        // ------------------------------------------------------------------ numbers, durations, dates (same output as the Mac version)
        /// <summary>"80%" / "80 %"</summary>
        public static string Percent(int value) => Lang == "fr" ? value + " %" : value + "%";

        /// <summary>"7.2 W" / "7,2 W"</summary>
        public static string Watts(double value) => value.ToString("0.0", Culture) + " W";

        /// <summary>"52,000" / "52 000"</summary>
        public static string Integer(double value) => Math.Round(value).ToString("#,0", Culture).Replace(' ', ' ').Replace(' ', ' ');

        /// <summary>"3h05"</summary>
        public static string HoursMinutes(int minutes) => (minutes / 60) + "h" + (minutes % 60).ToString("00", CultureInfo.InvariantCulture);

        /// <summary>"12 min" below one hour, "1h05" above.</summary>
        public static string Duration(int minutes) => minutes < 60 ? minutes + " min" : HoursMinutes(minutes);

        /// <summary>"2 years and 3 months" / "2 ans et 3 mois"</summary>
        public static string Age(int years, int months)
        {
            var parts = new List<string>();
            if (years > 0) parts.Add(years > 1 ? T("years", years) : T("year"));
            if (months > 0) parts.Add(months > 1 ? T("months", months) : T("month"));
            return parts.Count == 0 ? T("less_than_a_month") : string.Join(T("and"), parts);
        }

        /// <summary>"October 23, 2023" / "23 octobre 2023"</summary>
        public static string LongDate(DateTime d) => Lang == "fr" ? d.ToString("d MMMM yyyy", Culture) : d.ToString("MMMM d, yyyy", Culture);

        // ------------------------------------------------------------------ tables
        private static readonly Dictionary<string, string> En = new Dictionary<string, string>
        {
            ["year"] = "1 year",
            ["years"] = "{0} years",
            ["month"] = "1 month",
            ["months"] = "{0} months",
            ["and"] = " and ",
            ["less_than_a_month"] = "less than a month",

            // tray icon tooltip
            ["no_battery"] = "No battery",
            ["calculating"] = "calculating…",
            ["tip_left"] = "{0} left",
            ["tip_until_full"] = "{0} until full",

            // menu: battery
            ["state_charging"] = "charging",
            ["state_plugged"] = "plugged in",
            ["state_battery"] = "on battery",
            ["battery"] = "Battery: {0} — {1}",
            ["live_estimate"] = "Live estimate: {0}",
            ["windows_estimate"] = "Windows estimate: {0}",
            ["full_in"] = "Fully charged in: {0}",
            ["current_draw"] = "Current draw: {0}",
            ["charging_power"] = "Charging power: {0}",
            ["no_battery_menu"] = "No battery found on this PC",

            // menu: health
            ["capacity"] = "Capacity: {0} of original ({1} / {2} mWh)",
            ["cycles"] = "Charge cycles: {0}",
            ["age_made"] = "Age: {0} (made on {1})",

            // menu: power-hungry apps
            ["hungry_header"] = "Apps using the most power — click to close",
            ["nothing_hungry"] = "   Nothing power-hungry right now 👍",
            ["app_cpu"] = "{0} — {1} CPU",
            ["gain_if_closed"] = " · ≈ +{0} if closed",

            // menu: settings
            ["use_live"] = "Live estimate (reacts fast)",
            ["use_windows"] = "Windows estimate (more stable)",
            ["icon_percent"] = "Show the percentage in the icon",
            ["hog_alerts"] = "Alert me when an app drains the battery",
            ["refresh_every"] = "Refresh: every {0} s",
            ["every_second"] = "Every second",
            ["every_minute"] = "Every minute",
            ["every_seconds"] = "Every {0} seconds",
            ["start_at_login"] = "Start with Windows",
            ["language"] = "Language / Langue",
            ["lang_auto"] = "Automatic (Windows language)",
            ["lang_en"] = "English",
            ["lang_fr"] = "Français",
            ["updates"] = "Updates",
            ["check_now"] = "Check for updates now",
            ["check_auto"] = "Check automatically (once a day)",
            ["install_update"] = "Install version {0}…",
            ["website"] = "Website (GitHub)",
            ["version"] = "SuperBattery — version {0}",
            ["uninstall"] = "Uninstall…",
            ["quit"] = "Quit (and don't start with Windows)",

            // notifications and dialogs
            ["hog_title"] = "{0} is draining your battery",
            ["hog_body"] = "It is using {0} of the processor.",
            ["hog_gain"] = " Closing it would give you about {0} more.",
            ["installed_title"] = "SuperBattery is installed",
            ["installed_text"] = "Your battery time left is in the notification area, near the clock. Click it for the details. SuperBattery starts with Windows.",
            ["updated_title"] = "SuperBattery updated",
            ["updated_text"] = "You now have version {0}.",
            ["install_failed"] = "SuperBattery could not be installed: {0}",
            ["update_available_title"] = "SuperBattery {0} is available",
            ["update_available_text"] = "SuperBattery {0} is available (you have {1}).\n\nInstall it now? SuperBattery restarts automatically.",
            ["update_notification"] = "Right-click the SuperBattery icon to install it.",
            ["update_none"] = "SuperBattery is up to date (version {0}).",
            ["update_check_failed"] = "Could not check for updates: {0}",
            ["update_failed"] = "The update failed: {0}",
            ["uninstall_title"] = "Uninstall SuperBattery",
            ["uninstall_confirm"] = "Uninstall SuperBattery?\n\nThe app, its settings and its startup entry will be removed.",
            ["uninstall_done"] = "SuperBattery has been uninstalled.",
            ["shortcut_description"] = "Battery time left and the apps that drain it",
        };

        private static readonly Dictionary<string, string> Fr = new Dictionary<string, string>
        {
            ["year"] = "1 an",
            ["years"] = "{0} ans",
            ["month"] = "1 mois",
            ["months"] = "{0} mois",
            ["and"] = " et ",
            ["less_than_a_month"] = "moins d'un mois",

            ["no_battery"] = "Pas de batterie",
            ["calculating"] = "calcul…",
            ["tip_left"] = "{0} restantes",
            ["tip_until_full"] = "{0} avant la charge complète",

            ["state_charging"] = "en charge",
            ["state_plugged"] = "branché",
            ["state_battery"] = "sur batterie",
            ["battery"] = "Batterie : {0} — {1}",
            ["live_estimate"] = "Estimation en direct : {0}",
            ["windows_estimate"] = "Estimation Windows : {0}",
            ["full_in"] = "Charge complète dans : {0}",
            ["current_draw"] = "Consommation actuelle : {0}",
            ["charging_power"] = "Puissance de charge : {0}",
            ["no_battery_menu"] = "Aucune batterie sur ce PC",

            ["capacity"] = "Capacité : {0} de l'origine ({1} / {2} mWh)",
            ["cycles"] = "Cycles de charge : {0}",
            ["age_made"] = "Âge : {0} (fabriquée le {1})",

            ["hungry_header"] = "Apps qui consomment le plus — clic pour fermer",
            ["nothing_hungry"] = "   Rien de gourmand en ce moment 👍",
            ["app_cpu"] = "{0} — {1} CPU",
            ["gain_if_closed"] = " · ≈ +{0} si fermée",

            ["use_live"] = "Estimation en direct (réagit vite)",
            ["use_windows"] = "Estimation Windows (plus stable)",
            ["icon_percent"] = "Afficher le pourcentage dans l'icône",
            ["hog_alerts"] = "M'alerter quand une app vide la batterie",
            ["refresh_every"] = "Actualisation : toutes les {0} s",
            ["every_second"] = "Chaque seconde",
            ["every_minute"] = "Chaque minute",
            ["every_seconds"] = "Toutes les {0} secondes",
            ["start_at_login"] = "Démarrer avec Windows",
            ["language"] = "Language / Langue",
            ["lang_auto"] = "Automatique (langue de Windows)",
            ["lang_en"] = "English",
            ["lang_fr"] = "Français",
            ["updates"] = "Mises à jour",
            ["check_now"] = "Rechercher maintenant",
            ["check_auto"] = "Rechercher automatiquement (une fois par jour)",
            ["install_update"] = "Installer la version {0}…",
            ["website"] = "Site web (GitHub)",
            ["version"] = "SuperBattery — version {0}",
            ["uninstall"] = "Désinstaller…",
            ["quit"] = "Quitter (et ne plus démarrer avec Windows)",

            ["hog_title"] = "{0} vide ta batterie",
            ["hog_body"] = "Elle utilise {0} du processeur.",
            ["hog_gain"] = " En la fermant, tu gagnerais environ {0}.",
            ["installed_title"] = "SuperBattery est installé",
            ["installed_text"] = "Ton autonomie restante s'affiche dans la zone de notification, près de l'horloge. Clique dessus pour le détail. SuperBattery démarre avec Windows.",
            ["updated_title"] = "SuperBattery mis à jour",
            ["updated_text"] = "Tu as maintenant la version {0}.",
            ["install_failed"] = "SuperBattery n'a pas pu être installé : {0}",
            ["update_available_title"] = "SuperBattery {0} est disponible",
            ["update_available_text"] = "SuperBattery {0} est disponible (tu as la {1}).\n\nL'installer maintenant ? SuperBattery redémarre automatiquement.",
            ["update_notification"] = "Clic droit sur l'icône de SuperBattery pour l'installer.",
            ["update_none"] = "SuperBattery est à jour (version {0}).",
            ["update_check_failed"] = "Impossible de rechercher les mises à jour : {0}",
            ["update_failed"] = "La mise à jour a échoué : {0}",
            ["uninstall_title"] = "Désinstaller SuperBattery",
            ["uninstall_confirm"] = "Désinstaller SuperBattery ?\n\nL'app, ses réglages et son lancement au démarrage seront supprimés.",
            ["uninstall_done"] = "SuperBattery a été désinstallé.",
            ["shortcut_description"] = "Autonomie restante et apps qui vident la batterie",
        };
    }
}
