using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace Craft.Blazor.Application;

public sealed class ApplicationText(IConfiguration configuration)
{
    private static readonly Dictionary<string, string> Arabic = new()
    {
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

    public CultureInfo Culture { get; private set; } = configuration["Workspace:Language"] is string language
        ? CultureInfo.GetCultureInfo(language) : CultureInfo.CurrentUICulture;

    public string Direction => Culture.TextInfo.IsRightToLeft ? "rtl" : "ltr";

    public string this[string key] => configuration[$"Workspace:Translations:{Culture.Name}:{key}"]
        ?? configuration[$"Workspace:Translations:{Culture.TwoLetterISOLanguageName}:{key}"]
        ?? (Culture.TwoLetterISOLanguageName == "ar" ? Arabic.GetValueOrDefault(key, key) : key);

    public void UseCulture(string language) => Culture = CultureInfo.GetCultureInfo(language);
}
