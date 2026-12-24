namespace UncheckyNg.Core;

public static class DefaultRules
{
    public const int CurrentSchemaVersion = 8;

    public static RulesConfig Create() => new()
    {
        SchemaVersion = CurrentSchemaVersion,

        InstallerWindowClasses =
        [
            "TWizardForm",
            "TSetupForm",
            "TMainForm",
            "THtmlUIForm",
            "TInstallerForm",
            "TfrmASCDownloader",
            "MsiDialogCloseClass",
            "MsiDialogNoCloseClass",
            "InstallShield_Win",
            "GLBSInstall",
            "GLBSWizard",
            "InstallerWindowClass",
            "AnvsoftNsisSkinFrame",
            "ExpressFilesInstallerClass",
            "OFFERCAST3_WNDCLASS",
            "OptimumInstaller",
            "RealNetworks.Installer",
            "VirtualEarth3DInstallWindow",
            "SUMATRA_PDF_INSTALLER_FRAME",
            "AVGInstall_HtmlWindow",
            "avastSfxProgressClass",
            "Win32.HtmlDialogClass",
            "DLG_HtmlWindow",
            "Q360InstallerMainWnd",
            "Q360InstallerMainWndSilent",
            "360se6_Install_Frame_Wnd"
        ],

        InstallerTitlePatterns =
        [
            @"\bsetup\b",
            @"\binstall(er|ing|ation)?\b",
            @"\bwizard\b",
            @"\bdownloader\b",
            @"установк[аиеуо]",
            @"установщик",
            @"инсталлятор",
            @"мастер\s+установки",
            @"мастер\s+настройки"
        ],

        InstallerProcessPatterns =
        [
            @"setup",
            @"install",
            @"installer",
            @"instup",
            @"downloader",
            @"updater"
        ],

        ExcludedProcesses =
        [
            "UncheckyNg",
            "UncheckyNg.App",
            "UncheckyNg.Setup",
            "UncheckyNg_Setup",
            "UncheckyNg.Tests",
            "explorer",
            "devenv",
            "Code",
            "chrome",
            "msedge",
            "firefox",
            "opera",
            "brave",
            "vivaldi",
            "browser",
            "palemoon",
            "notepad",
            "notepad++",
            "mmc",
            "regedit",
            "Taskmgr",
            "cmd",
            "powershell",
            "pwsh",
            "WindowsTerminal",
            "conhost",
            "SearchHost",
            "ShellExperienceHost",
            "StartMenuExperienceHost",
            "ApplicationFrameHost",
            "SystemSettings",
            "control",
            "mstsc",
            "winword",
            "excel",
            "powerpnt",
            "outlook",
            "thunderbird",
            "telegram",
            "discord",
            "slack",
            "teams",
            "steam",
            "epicgameslauncher"
        ],

        ExcludedProcessPatterns =
        [
            @"uninst"
        ],

        LicenseGuardPatterns =
        [
            @"\blicen[cs]e(\s+agreement)?\b",
            @"\beula\b",
            @"\bend[\s-]+user\b",
            @"\bterms\s+(of\s+(use|service)|and\s+conditions)\b",
            @"\bprivacy\s+policy\b",
            @"\bi\s+accept\s+the\s+(agreement|terms|licen[cs]e)\b",
            @"\baccept\s+the\s+agreement\b",
            @"лицензионн\w*\s+соглашени",
            @"услови\w*\s+(использовани|соглашени|лицензи)",
            @"принимаю\s+(услови|соглашени|лицензи)",
            @"согласен\s+с\s+(услови|соглашени|лицензи)",
            @"политик\w*\s+конфиденциальност",
            @"пользовательск\w*\s+соглашени"
        ],

        CoreOptionGuardPatterns =
        [
            @"\bdesktop\s+(icon|shortcut)\b",
            @"\bstart\s+menu\s+(folder|shortcut|icon)\b",
            @"\bquick\s+launch\b",
            @"\badd\s+.{0,25}\bto\s+(system\s+)?path\b",
            @"\bfile\s+association",
            @"\bregister\s+file\s+types?\b",
            @"\b(run|launch|start|open)\b.{0,40}\b(after|now|when\s+setup|on\s+finish|automatically)\b",
            @"\bcreate\s+a?\s*shortcut\b",
            @"\ball\s+users\b",
            @"\bjust\s+for\s+me\b",
            @"\bcheck\s+for\s+updates\b",
            @"\brestart\s+(now|later|computer|windows)\b",
            @"\breboot\b",
            @"\b(remove|delete)\s+(saved\s+)?settings\b",
            @"ярлык\s+на\s+рабочем\s+столе",
            @"меню\s+[«""]?пуск[»""]?",
            @"панел\w*\s+быстрого\s+запуска",
            @"добавить\s+.{0,25}\bв\s+path\b",
            @"ассоциир\w*\s+файл",
            @"(запустить|открыть)\b.{0,40}\b(после|сейчас|по\s+завершении)",
            @"создать\s+ярлык",
            @"для\s+всех\s+пользователей",
            @"только\s+для\s+меня",
            @"провер\w*\s+обновлени",
            @"перезагруз\w*",
            @"удалить\s+(сохран[её]нн\w*\s+)?настройк"
        ],

        OptOutNegationPatterns =
        [
            @"^\s*(no[\s,]+thanks?|no[\s,]+i\s+(don'?t|do\s+not))\b",
            @"^\s*(don'?t|do\s+not)\s+(install|add|change|set|include|enable|download)\b",
            @"^\s*(skip|decline|disable|prevent)\b",
            @"^\s*(нет[\s,]+спасибо|не\s+устанавливать|не\s+добавлять|не\s+менять|не\s+изменять|не\s+включать|отказаться|пропустить)\b"
        ],

        OfferPhrasePatterns =
        [
            @"\b(toolbar|browser\s+extension|browser\s+add[\s-]?on|browser\s+plugin|browser\s+helper|search\s+plugin)\b",
            @"\b(set|make|change)\b.{0,45}\b(home\s*page|start\s*page|default\s+search|search\s+engine|search\s+provider|default\s+browser|new\s+tab)\b",
            @"\b(keep|protect)\b.{0,30}\b(home\s*page|search\s+settings)\b",
            @"\b(sponsored|partner)\s+(offer|software|program|app|application|product)\b",
            @"\b(optional|additional)\s+(offer|software|program|bundle|component)\b",
            @"\b(special|recommended)\s+offer\b",
            @"\b(also|additionally)\s+install\b",
            @"\byes[\s,]+(i\s+would\s+like\s+to\s+)?install\b",
            @"\binstall\s+(the\s+)?(recommended|free|bonus|partner)\s+(app|program|software|extension|toolbar|browser)\b",
            @"\bfree\s+trial\b.{0,30}\bof\b",
            @"\bsend\s+(anonymous\s+)?(usage|diagnostic|telemetry|statistics)\b",
            @"\bhelp\s+improve\b.{0,30}\bby\s+sending\b",
            @"\bsubscribe\s+to\s+(our\s+)?newsletter\b",
            @"\bantivirus\b.{0,40}\b(clean|accelerat|optimiz|protect|boost)",
            @"\b(clean|accelerat|optimiz|boost)\w*\s+(and|&|\+)\s+(clean|accelerat|optimiz|boost)\w*.{0,25}\b(pc|computer|windows|system)\b",
            @"\binstall\s+the\s+proposed\s+(software|program|app)\b",
            @"\bhelp\s+.{1,30}\bremain\s+free\b",
            @"антивирус\w*.{0,40}(очистк|ускорени|оптимизаци|защит)",
            @"(очистк|ускорени|оптимизаци|защит)\w*\s+и\s+(очистк|ускорени|оптимизаци|защит)\w*.{0,25}(пк|компьютер|систем)",
            @"установ\w*\s+предлагаем\w*\s+(по|программ)",
            @"панел\w*\s+инструментов",
            @"(расширени|дополнени|надстройк)\w*.{0,35}(для\s+)?браузер",
            @"(настройк\w*\s+)?быстрого\s+доступа\s+к\s+поиск",
            @"(поиск\w*\s+и\s+сервис\w*|сервис\w*\s+поиск)",
            @"(сделать|установить|изменить|назначить)\b.{0,50}(домашн\w*\s+страниц|стартов\w*\s+страниц|поисков\w*\s+систем|поиск\w*\s+по\s+умолчанию|браузер\w*\s+по\s+умолчанию|нов\w*\s+вкладк)",
            @"(установить|добавить)\b.{0,40}(дополнительн\w*\s+(программ|по|компонент|расширени)|рекомендуем\w*\s+(программ|по|браузер|приложени))",
            @"(также|вместе\s+с\s+этим|дополнительно)\s+(установить|добавить|загрузить)",
            @"рекомендуем\s+установить",
            @"партн[её]рск\w*\s+(предложени|программ|по)",
            @"специальн\w*\s+предложени",
            @"рекламн\w*\s+(модул|программ|компонент|предложени)",
            @"пробн\w*\s+верси\w*.{0,30}\b(установ|актив|попроб)",
            @"отправлять\s+(анонимн\w*\s+)?(статистик|данные\s+об\s+использовании|отч[её]ты)",
            @"подписаться\s+на\s+рассылк",
            @"да[\s,]+установить\b"
        ],

        SecondaryBrandKeywords =
        [
            "ask toolbar",
            "babylon",
            "delta search",
            "sweetpacks",
            "conduit",
            "opencandy",
            "web companion",
            "webdiscover",
            "bytefence",
            "segurazo",
            "yandex",
            "яндекс",
            "amigo",
            "амиго",
            "sputnik",
            "спутник",
            "mail.ru",
            "mysearch",
            "bing bar",
            "yahoo toolbar",
            "google toolbar",
            "mcafee",
            "norton",
            "avast",
            "avg",
            "360 total security",
            "360 security",
            "360 secure browser",
            "360 extreme browser",
            "360 browser",
            "360 desktop",
            "qihoo",
            "totalav",
            "rav antivirus",
            "rav endpoint",
            "reasonlabs",
            "safer web",
            "scanguard",
            "pc protect",
            "ad-aware",
            "adaware",
            "lavasoft",
            "avira",
            "bitdefender",
            "kaspersky",
            "dr.web",
            "webroot",
            "panda",
            "opera",
            "opera gx",
            "wave browser",
            "shift browser",
            "orbitum",
            "kometa",
            "uran",
            "rambler",
            "рамблер",
            "chromium",
            "ccleaner",
            "driver booster",
            "driver updater",
            "driver easy",
            "advanced systemcare",
            "system mechanic",
            "pc app store",
            "outbyte",
            "restoro",
            "reimage",
            "altruistics",
            "iobit",
            "auslogics",
            "winzip",
            "world of tanks",
            "world of warships",
            "war thunder",
            "crossout",
            "raid shadow legends"
        ],

        ExpressRadioPatterns =
        [
            @"\b(express|recommended|quick|default|standard|typical|full)\b",
            @"\b(экспресс|быстр\w*|рекомендуем\w*|обычн\w*|стандартн\w*|полн\w*)\b"
        ],

        CustomRadioPatterns =
        [
            @"\b(custom|advanced|manual)\b",
            @"\b(выборочн\w*|расширенн\w*|ручн\w*|настройк\w*\s+параметр)\b"
        ],

        SuspiciousAcceptButtonPatterns =
        [
            @"^\s*(&?accept\s+offer|&?yes[\s,]+install|&?install\s+offer)\s*$",
            @"^\s*(принять\s+предложение|да[\s,]+установить)\s*$"
        ],

        // 37 adware/bundle CDN domains observed during analysis of unchecky_svc.exe (0.0.0.0 anomaly guard omitted)
        HostsBlockDomains =
        [
            "tracking.opencandy.com.s3.amazonaws.com",
            "media.opencandy.com",
            "cdn.opencandy.com",
            "tracking.opencandy.com",
            "api.opencandy.com",
            "api.recommendedsw.com",
            "rp.yefeneri2.com",
            "os.yefeneri2.com",
            "os2.yefeneri2.com",
            "installer.betterinstaller.com",
            "installer.filebulldog.com",
            "d3oxtn1x3b8d7i.cloudfront.net",
            "inno.bisrv.com",
            "nsis.bisrv.com",
            "cdn.file2desktop.com",
            "cdn.goateastcach.us",
            "cdn.guttastatdk.us",
            "cdn.inskinmedia.com",
            "cdn.insta.oibundles2.com",
            "cdn.insta.playbryte.com",
            "cdn.llogetfastcach.us",
            "cdn.montiera.com",
            "cdn.msdwnld.com",
            "cdn.mypcbackup.com",
            "cdn.ppdownload.com",
            "cdn.riceateastcach.us",
            "cdn.shyapotato.us",
            "cdn.solimba.com",
            "cdn.tuto4pc.com",
            "cdn.appround.biz",
            "cdn.bigspeedpro.com",
            "cdn.bispd.com",
            "cdn.bisrv.com",
            "cdn.cdndp.com",
            "cdn.download.sweetpacks.com",
            "cdn.dpdownload.com",
            "cdn.visualbee.net"
        ],

        BlockedApps =
        [
            new BlockedAppRule
            {
                Id = "yandex-browser",
                Name = "Yandex (Yandex.exe и браузер)",
                Enabled = true,
                ProcessNames =
                [
                    "Yandex.exe",
                    "Yandex*.exe",
                    "YandexWorking.exe",
                    "browser.exe",
                    "browser_proxy.exe"
                ],
                PathPatterns =
                [
                    @"\Downloads\Yandex.exe",
                    @"\AppData\Local\Yandex\",
                    @"\Yandex\YandexBrowser\",
                    @"\Program Files\Yandex\",
                    @"\Program Files (x86)\Yandex\"
                ],
                CommandLinePatterns = [],
                WindowTitlePatterns = [],
                PublisherPatterns =
                [
                    "YANDEX LLC",
                    "OOO Yandex",
                    "ООО «Яндекс»",
                    "ООО \"Яндекс\""
                ],
                ProductPatterns =
                [
                    "Yandex Browser",
                    "Яндекс Браузер",
                    "Яндекс.Браузер",
                    "Yandex Pack"
                ],
                OriginalFileNames =
                [
                    "Yandex.exe",
                    "YandexWorking.exe",
                    "browser_proxy.exe"
                ]
            },
            new BlockedAppRule
            {
                Id = "max-messenger",
                Name = "MAX (MAX.msi и приложение)",
                Enabled = true,
                ProcessNames =
                [
                    "max.exe",
                    "max-service.exe",
                    "MAXSetup*.exe",
                    "max_setup*.exe"
                ],
                PathPatterns =
                [
                    @"\Downloads\MAX.msi",
                    @"\AppData\Local\MAX\",
                    @"\AppData\Local\Programs\MAX\",
                    @"\Program Files\MAX\",
                    @"\Program Files (x86)\MAX\"
                ],
                CommandLinePatterns =
                [
                    @"Downloads\\MAX\.msi\b",
                    @"(?:^|[\s""'\\])MAX\.msi(?=$|[\s""'])"
                ],
                WindowTitlePatterns =
                [
                    @"^\s*MAX(\s+(Setup|Installer|\d|\-|—).*)?$",
                    @"установк\w*\s+MAX\b"
                ],
                PublisherPatterns =
                [
                    "Communication Platform",
                    "Коммуникационная платформа"
                ],
                ProductPatterns =
                [
                    "MAX Messenger",
                    "Мессенджер MAX"
                ],
                OriginalFileNames =
                [
                    "max.exe",
                    "max-service.exe"
                ]
            },
            new BlockedAppRule
            {
                Id = "360-total-security",
                Name = "360 Total Security (360TS_Setup_Mini.exe и установщики 360)",
                Enabled = true,
                ProcessNames =
                [
                    "360TS_Setup*.exe",
                    "360Installer*.exe",
                    "360Inst*.exe",
                    "360extremebrowser*.exe",
                    "360se*.exe",
                    "360se6.exe",
                    "360secore.exe",
                    "360chrome*.exe",
                    "360browser*.exe",
                    "360Desktop*.exe",
                    "QHSafeMain.exe",
                    "QHSafeTray.exe"
                ],
                PathPatterns =
                [
                    @"\Downloads\360TS_Setup_Mini.exe",
                    @"\360TS_Setup",
                    @"\360se",
                    @"\360se6\",
                    @"\360\Total Security\",
                    @"\360\360safe\",
                    @"\360Browser\",
                    @"\360Chrome\"
                ],
                CommandLinePatterns = [],
                WindowTitlePatterns = [],
                PublisherPatterns =
                [
                    "Qihoo 360",
                    "Beijing Qihu",
                    "Qihu Technology",
                    "360.cn"
                ],
                ProductPatterns =
                [
                    "360 Total Security",
                    "360安全浏览器",
                    "360极速浏览器",
                    "360 Secure Browser",
                    "360 Extreme Browser",
                    "360 Browser",
                    "360 Desktop"
                ],
                OriginalFileNames =
                [
                    "360Installer.exe",
                    "360TS_Setup.exe",
                    "360TS_Setup_Mini.exe",
                    "360se.exe",
                    "360se6.exe",
                    "360secore.exe",
                    "360chrome.exe",
                    "360browser.exe",
                    "QHSafeMain.exe",
                    "QHSafeTray.exe"
                ]
            }
        ]
    };
}
