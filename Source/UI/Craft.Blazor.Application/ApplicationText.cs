using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace Craft.Blazor.Application;

public sealed class ApplicationText(IConfiguration configuration, WorkspaceDefaults defaults)
{
    private static readonly Dictionary<string, string> Arabic = new()
    {
        ["Language and region"] = "اللغة والمنطقة",
        ["Default language"] = "اللغة الافتراضية",
        ["Use workspace default"] = "استخدام إعداد مساحة العمل",
        ["Use application default"] = "استخدام إعداد التطبيق",
        ["Format preview"] = "معاينة التنسيق",
        ["Edit"] = "تعديل", ["Back to list"] = "العودة إلى القائمة",
        ["Toggle density"] = "تبديل الكثافة",
        ["View"] = "عرض", ["Work orders"] = "طلبات العمل", ["Completed"] = "مكتمل", ["Open orders"] = "طلبات مفتوحة",
        ["Workspace"] = "مساحة العمل", ["Work"] = "العمل", ["Overview"] = "نظرة عامة",
        ["Personal"] = "شخصي", ["Management"] = "الإدارة", ["Administration"] = "الإدارة",
        ["Notifications"] = "الإشعارات", ["Preferences"] = "التفضيلات", ["Application settings"] = "إعدادات التطبيق",
        ["Search and commands"] = "البحث والأوامر", ["Menu"] = "القائمة", ["Inbox"] = "الوارد",
        ["Find a page, record or action"] = "ابحث عن صفحة أو سجل أو إجراء", ["Close"] = "إغلاق",
        ["No matching commands"] = "لا توجد نتائج", ["Skip to content"] = "انتقل إلى المحتوى",
        ["Ctrl / ⌘ + K to search"] = "للبحث Ctrl / ⌘ + K", ["Toggle dark theme"] = "تبديل المظهر الداكن",
        ["Refresh"] = "تحديث", ["Breadcrumb"] = "مسار التنقل", ["Unavailable"] = "غير متاح",
        ["Dark theme"] = "المظهر الداكن", ["Compact layout"] = "تخطيط مضغوط",
        ["These choices last for this preview."] = "هذه الخيارات مؤقتة للمعاينة.",
        ["Changes are saved to your account."] = "يتم حفظ التغييرات في حسابك.",
        ["Workspace name"] = "اسم مساحة العمل", ["Announcement"] = "إعلان", ["Save settings"] = "حفظ الإعدادات",
        ["Accept new work orders"] = "قبول طلبات العمل الجديدة", ["Recent work"] = "أحدث الأعمال",
        ["Unread notifications"] = "إشعارات غير مقروءة", ["Mark all as read"] = "قراءة الكل",
        ["Newest messages"] = "أحدث الرسائل", ["Older messages"] = "رسائل أقدم",
        ["Read"] = "مقروء", ["New"] = "جديد", ["No notifications yet."] = "لا إشعارات حتى الآن.",
        ["Changes saved."] = "تم حفظ التغييرات.", ["Notifications read."] = "تمت قراءة الإشعارات.",
        ["This page is unavailable."] = "هذه الصفحة غير متاحة.", ["Retry"] = "إعادة المحاولة",
        ["Loading workspace…"] = "جارٍ تحميل مساحة العمل…",
        ["Workspace access is unavailable. Contact your administrator."] = "تعذر الوصول. تواصل مع المسؤول.",
        ["Changes were not saved. Check your access and the latest values."] = "لم يتم الحفظ. راجع الصلاحيات والقيم الحالية.",
        ["The workspace could not be loaded."] = "تعذر تحميل مساحة العمل.",
        ["This view could not be displayed."] = "تعذر عرض هذه الصفحة."
    };

    private static readonly Dictionary<string, string> French = new()
    {
        ["Language and region"] = "Langue et région", ["Default language"] = "Langue par défaut",
        ["Use workspace default"] = "Selon l’espace de travail", ["Use application default"] = "Selon l’application",
        ["Format preview"] = "Aperçu du format", ["Toggle density"] = "Changer la densité",
        ["View"] = "Afficher", ["Work orders"] = "Ordres de travail", ["Completed"] = "Terminés",
        ["Open orders"] = "Ordres ouverts", ["Workspace"] = "Espace de travail", ["Work"] = "Travail",
        ["Overview"] = "Vue d’ensemble", ["Personal"] = "Personnel", ["Management"] = "Gestion",
        ["Administration"] = "Administration", ["Notifications"] = "Notifications", ["Preferences"] = "Préférences",
        ["Application settings"] = "Paramètres de l’application", ["Search and commands"] = "Recherche et commandes",
        ["Menu"] = "Menu", ["Inbox"] = "Boîte de réception", ["Close"] = "Fermer",
        ["Find a page, record or action"] = "Rechercher une page, une fiche ou une action",
        ["No matching commands"] = "Aucune commande correspondante", ["Skip to content"] = "Aller au contenu",
        ["Ctrl / ⌘ + K to search"] = "Ctrl / ⌘ + K pour rechercher", ["Toggle dark theme"] = "Changer de thème",
        ["Refresh"] = "Actualiser", ["Breadcrumb"] = "Fil d’Ariane", ["Unavailable"] = "Indisponible",
        ["Dark theme"] = "Thème sombre", ["Compact layout"] = "Affichage compact",
        ["These choices last for this preview."] = "Ces choix s’appliquent à cet aperçu.",
        ["Changes are saved to your account."] = "Les modifications sont enregistrées dans votre compte.",
        ["Workspace name"] = "Nom de l’espace de travail", ["Announcement"] = "Annonce",
        ["Save settings"] = "Enregistrer les paramètres", ["Accept new work orders"] = "Accepter de nouveaux ordres",
        ["Recent work"] = "Travail récent", ["Unread notifications"] = "Notifications non lues",
        ["Mark all as read"] = "Tout marquer comme lu", ["Newest messages"] = "Messages récents",
        ["Older messages"] = "Messages précédents", ["Read"] = "Lu", ["New"] = "Nouveau",
        ["No notifications yet."] = "Aucune notification.", ["Changes saved."] = "Modifications enregistrées.",
        ["Notifications read."] = "Notifications lues.", ["This page is unavailable."] = "Cette page est indisponible.",
        ["Retry"] = "Réessayer", ["Loading workspace…"] = "Chargement de l’espace de travail…",
        ["Workspace access is unavailable. Contact your administrator."] = "Accès indisponible. Contactez votre administrateur.",
        ["Changes were not saved. Check your access and the latest values."] = "Échec de l’enregistrement. Vérifiez vos droits et les valeurs actuelles.",
        ["The workspace could not be loaded."] = "Impossible de charger l’espace de travail.",
        ["This view could not be displayed."] = "Impossible d’afficher cette vue.",
        ["Edit"] = "Modifier", ["Back to list"] = "Retour à la liste"
    };

    public ApplicationText(IConfiguration configuration) : this(configuration, new WorkspaceDefaults(configuration)) { }

    public WorkspaceDefaults Defaults => defaults;
    public CultureInfo Culture { get; private set; } = defaults.Culture;
    public string Direction => Culture.TextInfo.IsRightToLeft ? "rtl" : "ltr";

    public string this[string key]
    {
        get
        {
            for (CultureInfo current = Culture; current.Name.Length > 0; current = current.Parent)
            {
                if (configuration[$"Workspace:Translations:{current.Name}:{key}"] is string translation)
                    return translation;
            }

            return Culture.TwoLetterISOLanguageName switch
            {
                "ar" => Arabic.GetValueOrDefault(key, key),
                "fr" => French.GetValueOrDefault(key, key),
                _ => key
            };
        }
    }

    public string Format(IFormattable value, string? format = null) => value.ToString(format, Culture);

    public string Display(object? value) => value switch
    {
        IFormattable formattable => Format(formattable),
        _ => value?.ToString() ?? ""
    };

    public void Apply(WorkspaceSettings settings, Appearance appearance)
        => Culture = defaults.Resolve(settings, appearance);

    public void UseCulture(string language) => Culture = CultureInfo.GetCultureInfo(language);
}
