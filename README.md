# أنوبيس · Anubis

**مدير الاتصال العكسي لهاتف أندرويد عبر USB / Wi-Fi ADB — لويندوز 11**
**USB Reverse Tethering Manager for Windows 11**

برنامج بواجهة عربية وإنجليزية، بملف EXE واحد، يشغّل ويوقف اتصال «الريفرس تيثرنغ» لهاتف أندرويد عبر إنترنت الكمبيوتر بضغطة زر، مبني على مشروع [gnirehtet](https://github.com/Genymobile/gnirehtet) مفتوح المصدر.

A single-file Windows 11 app (Arabic + English UI) that connects and disconnects Android USB reverse tethering with one click, built on top of the open-source gnirehtet project.

![أنوبيس — متصل](docs/screenshots/home-connected-ar.png)

## المزايا (Features)

- **زر واحد** للاتصال وقطع الاتصال، وحلقة حالة كبيرة بثلاث حالات: غير متصل / بانتظار خطوة على الهاتف / متصل، مع مؤقت الاتصال.
- **صفر إعداد**: البرنامج يحمل معه `adb` و `gnirehtet.exe` و `gnirehtet.apk` بداخله، ويستخرجها تلقائياً عند أول تشغيل. الجهاز يحتاج فقط تعطيل «تصحيح USB» (USB Debugging) مفعّل.
- **تثبيت التطبيق تلقائياً**: يتحقق من وجود تطبيق gnirehtet على الهاتف ويثبّته أو يحدّثه بنفسه، ويعالج حالات عدم التوافق.
- **فحص مشاكل ذكي**: 9 فحوصات (الكابل، إذن التصحيح، إصدار أندرويد، التطبيق، DNS الخاص، Always-on VPN، إنترنت الكمبيوتر، المنفذ، واجهة VPN) مع شرح سبب كل مشكلة وطريقة حلها.
- **إعادة اتصال تلقائية**: عند فصل الكابل أو إعادة توصيله، أو لو خرجت العملية unexpectedly أثناء الاتصال.
- **ADB لاسلكي (أندرويد 11+)**: نافذة إقران (Pair) واتصال (Connect) عبر Wi-Fi بدون كابل.
- **قياسات حية**: سرعة التنزيل والرفع، إجمالي البيانات، ومخطط حركة بياني تفاعلي.
- **عربي / إنجليزي** بضغطة واحدة مع اتجاه صحيح RTL / LTR.
- **أيقونة النظام (System Tray)**: الإغلاق يبقى في الخلفية ما لم تختار الخروج، وتشغيل تلقائي مع ويندوز.
- **تحديثات من داخل البرنامج**: الإعدادات ← التحديثات ← «تحقق الآن» ← «تنزيل وتثبيت» (من GitHub Releases مع تحقق SHA-256).
- **شفافية كاملة**: يعمل محلياً بالكامل، لا يجمع أي بيانات.

## التنزيل (Download)

من صفحة [Releases](../../releases) نزّل `Anubis.exe` (ملف واحد، لا يحتاج تثبيت). أول تشغيل قد يظهر تحذير SmartScreen لأن الملف غير موقّع رقمياً: **More info ← Run anyway**.

## طريقة الاستخدام (Usage)

1. فعّل **خيارات المطور ← تصحيح USB (USB Debugging)** على الهاتف، ووصّله بالكمبيوتر بكابل بيانات.
2. افتح أنوبيس واضغط **اتصال**.
3. أول مرة: اقبل بصمة التصحيح (Allow USB debugging) على الهاتف، ثم اقبل طلب إنشاء اتصال VPN من تطبيق gnirehtet.
4. للاسلكي: اضغط زر **لاسلكي** في بطاقة الهاتف، وفعّل «تصحيح لاسلكي» على أندرويد 11+ ثم الصق رمز الإقران والعنوان.

الشاشات: [غير متصل](docs/screenshots/home-idle-ar.png) · [بانتظار الموافقة](docs/screenshots/home-waiting-ar.png) · [متصل بالإنجليزية](docs/screenshots/home-connected-en.png) · [فحص المشاكل](docs/screenshots/diagnostics-ar.png) · [الإعدادات](docs/screenshots/settings-ar.png)

| غير متصل | بانتظار الموافقة |
| --- | --- |
| ![idle](docs/screenshots/home-idle-ar.png) | ![waiting](docs/screenshots/home-waiting-ar.png) |

## حل المشاكل الشائعة (Troubleshooting)

| المشكلة | الحل |
| --- | --- |
| الهاتف غير ظاهر | جرّب كابل بيانات آخر ومنفذ USB خلفي، وغيّر وضع USB إلى File Transfer (MTP)، وتأكد من تصحيح USB |
| «غير مصرَّح» (Unauthorized) | اقبل نافذة «Allow USB debugging» على الهاتف؛ لو لم تظهر: `adb kill-server` ثم أعد التوصيل |
| الاتصال ينجح لكن لا إنترنت على الهاتف | الكمبيوتر نفسه يجب أن يكون متصلاً بالإنترنت، وأوقف VPN/بروكسي الكمبيوتر مؤقتاً |
| فشل تثبيت التطبيق | احذف تطبيق gnirehtet القديم من الهاتف ثم أعد المحاولة (البرنامج يحاول ذلك تلقائياً عند خطأ التوقيع) |
| المنفذ مشغول | غيّره من الإعدادات ← متقدم (الافتراضي 31416) |
| الخادم لا يظهر | افتح «سجل الاتصالات» و«فحص المشاكل»؛ الخطوات مكتوبة بالتفصيل |

## البناء من المصدر (Build from source)

يتطلب [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) على ويندوز:

```powershell
git clone https://github.com/big7ob1/Anubis.git
cd Anubis
./scripts/prepare-embedded.ps1        # ينزّل gnirehtet 2.5.1 + Android platform-tools إلى Assets/Embedded/win-x64
dotnet test tests/Anubis.Tests/Anubis.Tests.csproj -c Release
dotnet publish src/Anubis/Anubis.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o dist
```

الناتج: `dist/Anubis.exe` (ملف واحد ~50 ميجابايت، يتضمن adb و gnirehtet والتطبيق والخطوط العربية).

بنية المشروع (Project layout):

```
src/Anubis.Core/      منطق الاتصال: الأجهزة، gnirehtet، التشخيص، الإعدادات، التحديثات، الترجمة
src/Anubis/           واجهة Avalonia 11 (نوافذ، عناصر مخصصة، خطوط، أيقونات)
tests/Anubis.Tests/   اختبارات xUnit (تحليل المخرجات، التحديثات، دورة الاتصال الكاملة)
scripts/              تحميل الأدوات المدمجة وقت البناء
docs/                 دليل الإصدارات والتحديثات + الصور
```

## الإصدارات والتحديثات (Releases & Updates)

كل وسم `v*` يُنشئ بناءً تلقائياً عبر GitHub Actions وينشر `Anubis.exe` و `SHA256SUMS.txt` في Releases. زر «تحقق الآن» في الإعدادات يقرأ أحدث Release من GitHub API. التفاصيل الكاملة وطريقة النشر في [docs/RELEASE_AND_UPDATES.md](docs/RELEASE_AND_UPDATES.md).

> ملاحظة: سير العمل يُحفظ في المستودع تحت `.github/workflows/release.yml`. نسخة للرجوع في [docs/workflows/release.yml](docs/workflows/release.yml).

## الترخيص (License)

Apache License 2.0 — انظر [LICENSE](LICENSE) و [NOTICE](NOTICE).

يحتوي البرنامج على مكوّنات مفتوحة المصدر:
- [gnirehtet](https://github.com/Genymobile/gnirehtet) — Apache 2.0
- Android SDK Platform-Tools (adb) — Apache 2.0
- [Avalonia UI](https://avaloniaui.net) — MIT
- خطوط Noto (Kufi / Sans Arabic) — SIL Open Font License 1.1
