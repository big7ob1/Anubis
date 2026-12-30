# الإصدار والتحديثات · Releases & Auto-Update

## الصورة الكبيرة

```
الكود (main) ──► وسم إصدار v1.0.1 ──► GitHub Actions يبني Anubis.exe ──► GitHub Release (EXE + SHA256)
                                                                                │
                              المستخدم: الإعدادات ← التحديثات ← «تحقق الآن» ◄──────┘
                              └─► ينزّل، يتأكد من البصمة، يستبدل نفسه، ويعيد التشغيل
```

![دورة الإصدار](release-flow.png)

- **مصدر الحقيقة الوحيد**: صفحة Releases في مستودع GitHub (`big7ob1/Anubis`). كل إصدار جديد = Release فيه الأصلان `Anubis.exe` و `SHA256SUMS.txt`.
- **البناء يتم في السحابة**: GitHub Actions على `windows-latest` (اختبارات ← تحميل الأدوات ← نشر EXE واحد ← بصمات ← Release). لا نحتاج جهاز ويندوز وقت التطوير، ولا نرفع ملفات تنفيذية إلى المستودع.
- **البرنامج لا يرسل أي بيانات**: فحص التحديث مجرد طلب قراءة عام (GET) إلى GitHub API.

## التجهيز الأول (مرة واحدة)

1. **ملف سير العمل داخل `.github/workflows/release.yml`** — هذا المسار مطلوب حرفياً من GitHub، والاسم يبدأ بنقطة.
   - إن لم يكن موجوداً: من الصفحة الرئيسية للمستودع ← **Add file ← Create new file**.
   - في خانة الاسم اكتب حرفياً: `.github/workflows/release.yml`
   - الصق محتوى [docs/workflows/release.yml](workflows/release.yml) ثم Commit.
   - الملفان القديمان `release.yml` و `workflows/release.yml` (بدون نقطة) لا يفعّلهما GitHub؛ أزيلا في أول Pull Request.
2. **صلاحية إنشاء الإصدارات**: Settings ← Actions ← General ← Workflow permissions ← **Read and write permissions** ← Save.

## دورة التحديث اليومية (بعد التجهيز)

1. أعدّل الكود وأفتح Pull Request من فرع `iris/<اسم>` إلى `main`.
2. تراجع وتضغط **Merge pull request**.
3. تنشئ الإصدار: الصفحة الرئيسية ← Releases ← **Draft a new release**:
   - اختر وسم جديداً (Tag) مثل `v1.0.1` ثم **Publish release**.
4. GitHub Actions يبني `Anubis.exe` تلقائياً ويرفقه بالإصدار (خلال دقيقة إلى 4 دقائق تقريباً). جرّب أيضاً تشغيل سير العمل يدوياً من تبويب Actions ← Build & Release Anubis ← Run workflow لتنزيل نسخة تجريبية من Artifacts.
5. المستخدمون يفتحون: **الإعدادات ← التحديثات ← «تحقق الآن»** فيرون الإصدار الجديد وملاحظاته، ويضغطون **«تنزيل وتثبيت»** فينتهي كل شيء ويعيد البرنامج تشغيل نفسه على النسخة الجديدة.

## كيف يعمل زر التحديث داخل أنوبيس؟

1. **الفحص**: البرنامج يطلب `https://api.github.com/repos/big7ob1/Anubis/releases/latest` ويقارن `tag_name` مع إصدار البرنامج الحالي (فحص تلقائي صامت عند التشغيل إذا مضى أكثر من 24 ساعة، ويدوياً بزر «تحقق الآن»).
2. **العرض**: إن وُجد إصدار أحدث تظهر بطاقة: رقم الإصدار، تاريخ النشر، ملاحظات الإصدار، الحجم.
3. **التنزيل**: ينزّل الأصل `Anubis.exe` إلى `%LOCALAPPDATA%\Anubis\updates\Anubis-<tag>.exe` مع شريط تقدم.
4. **التحقق**: يحسب SHA-256 للملف المنزّل ويقارنه بالأصل `SHA256SUMS.txt` في نفس الإصدار (أو ببصمة `digest` التي يعرضها GitHub API). أي اختلاف يوقف التثبيت فوراً.
5. **التثبيت**: يكتب سكربت `apply-update.cmd` مؤقتاً: ينتظر خروج العملية الحالية عبر PID، يستبدل `Anubis.exe` بالجديد، ثم يعيد تشغيله. لا اختصارات ولا تثبيت من جديد، والإعدادات في `%APPDATA%\Anubis\settings.json` محفوظة.

## ملاحظات أمان

- كل التنزيل عبر HTTPS من `github.com` / `objects.githubusercontent.com` / `api.github.com` فقط.
- تحقق إلزامي من SHA-256 قبل أي استبدال.
- اختياري ومستحسن لاحقاً: توقيع الكود بشهادة Authenticode لتقليل تحذير SmartScreen عند أول تشغيل. حتى ذلك الحين يظهر التحذير مرة واحدة لكل إصدار.
- حد GitHub API بدون توثيق: 60 طلباً في الساعة لكل IP — أكثر من كافٍ لفحص يومي.

## الملفات

- `.github/workflows/release.yml` (نسخة للرجوع: `docs/workflows/release.yml`) — سير العمل: اختبارات، تحميل الأدوات، بناء عند كل وسم `v*` ونشر Release.
- `scripts/prepare-embedded.ps1` — يحمّل gnirehtet (Rust v2.5.1) و Android platform-tools (adb) وقت البناء إلى `src/Anubis/Assets/Embedded/win-x64/`.
- كود التحديث في التطبيق: `src/Anubis.Core/Services/UpdateService.cs` والواجهة في `src/Anubis/ViewModels/SettingsViewModel.cs`.
