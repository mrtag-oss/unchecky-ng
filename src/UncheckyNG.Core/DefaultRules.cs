namespace UncheckyNG.Core;

public static class DefaultRules
{
    public const int CurrentSchemaVersion = 14;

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
            @"мастер\s+настройки",
            @"встановленн\w*",
            @"інсталятор",
            @"майстер\s+встановлення",
            @"инсталиране",
            @"инсталация",
            @"инсталатор",
            @"\b(installationsassistent|einrichtung|instalaci[oó]n|instala[cç][aã]o|instal·laci[oó]|installazione|instalator|instalacja|kreator|instalace|pr[uů]vodce|installatie|installasjon|asennus|telep[ií]t[eé]s|telep[ií]t[oő]|instalare|instalacija|paigaldus|paigaldamine|diegimas|kurulum|y[uü]kleme|pemasangan)\b",
            @"\b(assistant\s+d['’]installation|procedura\s+guidata|c[aà]i\s+[dđ][aặ]t)\b",
            @"εγκατ[αά]σταση|התקנה|安装|安裝|インストール|セットアップ|설치"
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

        EmbeddedUpdaterProcesses =
        [
            "Zona"
        ],

        ExcludedProcesses =
        [
            "UncheckyNG",
            "UncheckyNG.App",
            "UncheckyNG.Setup",
            "UncheckyNG_Setup",
            "UncheckyNG.Tests",
            "explorer",
            "devenv",
            "Code",
            "Antigravity",
            "Cursor",
            "Windsurf",
            "rider64",
            "idea64",
            "webstorm64",
            "pycharm64",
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
            @"пользовательск\w*\s+соглашени",
            @"ліцензійн\w*\s+угод",
            @"умов\w*\s+використання",
            @"лицензион\w*\s+споразумение",
            @"\b(lizenz(vereinbarung|vertrag|bedingungen)|nutzungsbedingungen|contrat\s+de\s+licence|conditions\s+d['’]utilisation|acuerdo\s+de\s+licencia|contrato\s+de\s+licen[cç]a|acord\s+de\s+llic[eè]ncia|t[eé]rminos\s+de\s+uso|termos\s+de\s+uso|contratto\s+di\s+licenza|termini\s+di\s+utilizzo|licentieovereenkomst|umow\w*\s+licencyjn\w*|licen[cč]n[ií]\s+smlouv\w*|licensavtal|licensaftale|lisensavtale|k[aä]ytt[oö]oikeussopimus|licencszerz[oő]d[eé]s|acord\w*\s+de\s+licen[tț]\w*|licencn\w*\s+ugovor|litsentsileping\w*|licencijos\s+sutart\w*|lisans\s+s[oö]zle[sş]mes\w*|perjanjian\s+lisensi|th[oỏ]a\s+thu[aậ]n\s+gi[aấ]y\s+ph[eé]p)\b",
            @"άδεια\s+χρήσης|הסכם\s+רישיון|许可协议|授權合約|授权协议|服务条款|隱私權政策|隐私政策|使用許諾|利用規約|ライセンス|사용권\s*계약|이용\s*약관|라이선스"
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
            @"удалить\s+(сохран[её]нн\w*\s+)?настройк",
            @"ярлик\s+на\s+робочому\s+столі",
            @"пряк\s+път\s+на\s+работния\s+плот",
            @"\b(desktop[\s-]?(symbol|verkn[uü]pfung)|startmen[uü]|raccourci\s+sur\s+le\s+bureau|menu\s+d[eé]marrer|acceso\s+directo\s+en\s+el\s+escritorio|atalho\s+na\s+[aá]rea\s+de\s+trabalho|collegamento\s+sul\s+desktop|snelkoppeling\s+op\s+(het\s+)?bureaublad|skr[oó]t\s+na\s+pulpicie|z[aá]stupce\s+na\s+plo[sš]e|skrivbordsgenv[aä]g|skrivebordsgenvej|skrivebordssnarvei|ty[oö]p[oö]yd[aä]n\s+pikakuvake|asztali\s+parancsikon|comand[aă]\s+rapid[aă]\s+pe\s+desktop|pre[cč]ac\s+na\s+radnoj\s+povr[sš]ini|t[oö][oö]lauale\s+otsetee|nuorod\w*\s+darbalaukyje|masa[uü]st[uü]\s+k[iı]sayol\w*|pintasan\s+desktop|l[oố]i\s+t[aắ]t\s+tr[eê]n\s+m[aà]n\s+h[iì]nh)\b",
            @"συντόμευση\s+στην\s+επιφάνεια|קיצור\s+דרך\s+בשולחן\s+העבודה|桌面快捷方式|桌面捷徑|开始菜单|開始功能表|デスクトップ.{0,12}ショートカット|スタートメニュー|바탕\s*화면.{0,10}바로\s*가기|시작\s*메뉴"
        ],

        OptOutNegationPatterns =
        [
            @"^\s*(no[\s,]+thanks?|no[\s,]+i\s+(don'?t|do\s+not))\b",
            @"^\s*(don'?t|do\s+not)\s+(install|add|change|set|include|enable|download)\b",
            @"^\s*(skip|decline|disable|prevent)\b",
            @"^\s*(нет[\s,]+спасибо|не\s+устанавливать|не\s+добавлять|не\s+менять|не\s+изменять|не\s+включать|отказаться|пропустить)\b",
            @"^\s*(ні[\s,]+дякую|не\s+встановлювати|не\s+додавати|не\s+змінювати|не\s+инсталирай|не[\s,]+благодаря)\b",
            @"^\s*(nein[\s,]+danke|nicht\s+installieren|non[\s,]+merci|ne\s+pas\s+installer|no[\s,]+gracias|no\s+instalar|n[aã]o[\s,]+obrigado|n[aã]o\s+instalar|no[\s,]+grazie|non\s+installare|nee[\s,]+bedankt|niet\s+installeren|nie[\s,]+dzi[eę]kuj[eę]|nie\s+instaluj|ne[\s,]+d[eě]kuji|neinstalovat|nej[\s,]+tack|installera\s+inte|nej[\s,]+tak|installer\s+ikke|nei[\s,]+takk|ikke\s+installer|ei[\s,]+kiitos|[aä]l[aä]\s+asenna|nem[\s,]+k[oö]sz[oö]n[oö]m|ne\s+telep[ií]tse|nu[\s,]+mul[tț]umesc|nu\s+instala|ne[\s,]+hvala|ne\s+instaliraj|ei[\s,]+ait[aä]h|[aä]ra\s+paigalda|ne[\s,]+a[cč]i[uū]|nediegti|hay[iı]r[\s,]+te[sş]ekk[uü]rler|kurma|tidak[\s,]+terima\s+kasih|jangan\s+pasang|kh[oô]ng[\s,]+c[aả]m\s+[oơ]n|kh[oô]ng\s+c[aà]i)\b",
            @"^\s*(όχι[\s,]+ευχαριστώ|να\s+μην\s+εγκατασταθεί|לא[\s,]+תודה|אל\s+תתקין|不安装|不安裝|不要安装|不要安裝|インストールしない|설치하지\s*않)"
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
            @"да[\s,]+установить\b",
            @"панел\w*\s+інструментів|стартов\w*\s+сторінк|пошуков\w*\s+систем|лент\w*\s+с\s+инструменти|начална\s+страница|търсачка\s+по\s+подразбиране",
            @"\b(symbolleiste|startseite|standardsuchmaschine|gesponsert\w*|werbepartner|anonyme\s+nutzungsdaten|barre\s+d['’]outils|page\s+d['’]accueil|moteur\s+de\s+recherche\s+par\s+d[eé]faut|offre\s+partenaire|barra\s+de\s+herramientas|p[aá]gina\s+de\s+inicio|buscador\s+predeterminado|oferta\s+patrocinada|barra\s+de\s+ferramentas|p[aá]gina\s+inicial|mecanismo\s+de\s+pesquisa\s+padr[aã]o|barra\s+degli\s+strumenti|motore\s+di\s+ricerca\s+predefinito|pasek\s+narz[eę]dzi|stron[aę]\s+startow\w*|domy[sś]ln\w*\s+wyszukiwark\w*|panel\s+n[aá]stroj[uů]|domovsk\w*\s+str[aá]nk\w*|werkbalk|startpagina|standaardzoekmachine|ara[cç]\s+[cç]ubu[gğ]u|varsay[iı]lan\s+arama)\b",
            @"γραμμή\s+εργαλείων|αρχική\s+σελίδα|סרגל\s+כלים|דף\s+הבית|מנוע\s+חיפוש\s+ברירת\s+מחדל|工具栏|工具列|设为首页|設為首頁|默认搜索引擎|預設搜尋引擎|默认浏览器|預設瀏覽器|推荐安装|推薦安裝|ツールバー|ホームページに設定|既定の検索|툴바|시작\s*페이지|기본\s*검색"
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
            "webadvisor",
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
            @"\b(экспресс|быстр\w*|рекомендуем\w*|обычн\w*|стандартн\w*|полн\w*)\b",
            @"\b(швидк\w*|рекомендован\w*|звичай\w*|бърз\w*|препоръч\w*)\b",
            @"\b(schnell\w*|empfohlen\w*|rapide|recommand[eé]e?|r[aá]pid[ao]|recomendad[ao]|padr[aã]o|t[ií]pic[ao]|predefinit[ao]|standaard|aanbevolen|szybk\w*|zalecan\w*|rychl[aá]|doporu[cč]en[aá]|hurtig|anbefalet|anbefalt|snabb|rekommenderad|pika|suositeltu|gyors|aj[aá]nlott|rapid[aă]|recomandat[aă]|brza|preporu[cč]en\w*|kiir\w*|soovitatud|greit\w*|rekomenduojam\w*|h[iı]zl[iı]|[oö]nerilen|cepat|disarankan|nhanh|khuy[eế]n\s+ngh[iị])\b",
            @"γρήγορη|προτεινόμενη|מהירה|מומלצת|快速|推荐|推薦|标准|標準|高速|標準インストール|推奨|빠른|권장|표준"
        ],

        CustomRadioPatterns =
        [
            @"\b(custom|advanced|manual)\b",
            @"\b(выборочн\w*|расширенн\w*|ручн\w*|настройк\w*\s+параметр)\b",
            @"\b(вибірков\w*|розширен\w*|персонализиран\w*|разширен\w*)\b",
            @"\b(benutzerdefiniert\w*|erweitert\w*|personnalis[eé]e?|avanc[eé]e?|personalizad[ao]|avanzad[ao]|avan[cç]ad[ao]|personalizzat[ao]|avanzat[ao]|aangepast\w*|geavanceerd\w*|niestandardow\w*|zaawansowan\w*|vlastn[ií]|pokro[cč]il[eé]|brugerdefineret|egendefinert|anpassad|mukautettu|egy[eé]ni|halad[oó]|personalizat[aă]|prilago[dđ]en\w*|kohandatud|pasirinktin\w*|[oö]zel|geli[sş]mi[sş]|kustom|t[uù]y\s+ch[iỉ]nh)\b",
            @"προσαρμοσμένη|προχωρημένη|מותאמת\s+אישית|מתקדמת|自定义|自訂|高级|進階|カスタム|詳細設定|사용자\s*지정|고급"
        ],

        SuspiciousAcceptButtonPatterns =
        [
            @"^\s*(&?accept\s+offer|&?yes[\s,]+install|&?install\s+offer)\s*$",
            @"^\s*(принять\s+предложение|да[\s,]+установить)\s*$"
        ],

        OfferSkipAllButtonPatterns =
        [
            @"^\s*(skip\s+all(\s+offers?)?|decline\s+all(\s+offers?)?|decline\s+offer|skip\s+offer|reject\s+offer|no[\s,]+thanks?|no[\s,]+thank\s+you)\s*$",
            @"^\s*(пропустить\s+вс[её]|отклонить\s+вс[её]|отклонить\s+предложение|пропустить\s+предложение|нет[\s,]+спасибо)\s*$",
            @"^\s*(пропустити\s+все|відхилити\s+все|відхилити\s+пропозицію|ні[\s,]+дякую)\s*$",
            @"^\s*(alle\s+(überspringen|ablehnen)|angebot\s+ablehnen|nein[\s,]+danke)\s*$",
            @"^\s*(tout\s+(ignorer|refuser)|refuser\s+l['’]offre|non[\s,]+merci)\s*$",
            @"^\s*(omitir\s+todo|rechazar\s+todo|rechazar\s+oferta|no[\s,]+gracias)\s*$",
            @"^\s*(pomiń\s+wszystko|odrzuć\s+wszystko|odrzuć\s+ofertę|nie[\s,]+dziękuję)\s*$",
            @"^\s*(salta\s+tutto|rifiuta\s+tutto|no[\s,]+grazie|pular\s+tudo|recusar\s+tudo|não[\s,]+obrigad[oa])\s*$",
            @"^\s*(全部跳过|全部略過|拒绝全部|すべてスキップ|모두\s*건너뛰기)\s*$"
        ],

        OfferDeclineButtonPatterns =
        [
            @"^\s*(decline|skip|reject|disagree|do\s+not\s+accept|don['’]t\s+accept|do\s+not\s+install|don['’]t\s+install)\s*$",
            @"^\s*(отклонить|пропустить|отказаться|не\s+принимать|не\s+устанавливать)\s*$",
            @"^\s*(відхилити|пропустити|не\s+приймати|откажи|пропусни)\s*$",
            @"^\s*(ablehnen|überspringen|nicht\s+akzeptieren|refuser|ignorer|rechazar|omitir|rifiuta|salta|recusar|pular|odrzuć|pomiń|weigeren|overslaan|reddet|atla)\s*$",
            @"^\s*(拒绝|拒絕|跳过|略過|辞退|スキップ|거부|건너뛰기)\s*$"
        ],

        OfferAcceptButtonPatterns =
        [
            @"^\s*(accept|agree|i\s+agree|i\s+accept|accept\s*(&|and)\s*install|install|yes|continue|next)\s*$",
            @"^\s*(принять|согласен|согласиться|установить|да|далее|продолжить)\s*$",
            @"^\s*(прийняти|погоджуюсь|встановити|далі|приемам)\s*$",
            @"^\s*(akzeptieren|zustimmen|installieren|weiter|accepter|j['’]accepte|installer|suivant|aceptar|instalar|siguiente|accetta|aceitar|akceptuj|kabul\s+et)\s*$",
            @"^\s*(接受|同意|同意する|동의)\s*$"
        ],

        OfferBackButtonPatterns =
        [
            @"^\s*[<«←‹\s]*(back|go\s+back|previous|prev)\s*$",
            @"^\s*[<«←‹\s]*(назад|предыдущ\w*|попередн\w*|предишен)\s*$",
            @"^\s*[<«←‹\s]*(zurück|zurueck|précédent|retour|atrás|anterior|voltar|indietro|vorige|terug|wstecz|poprzedni\w*|zpět|tilbage|tilbake|tillbaka|föregående|edellinen|takaisin|vissza|înapoi|natrag|tagasi|atgal|geri|kembali|quay\s+lại)\s*$",
            @"^\s*[<«←‹\s]*(πίσω|προηγούμενο|הקודם|חזור|上一步|返回|戻る|이전|뒤로)\s*$"
        ],

        OfferPageContextPatterns =
        [
            @"\boptional\s+offers?\b",
            @"\badditional\s+offers?\b",
            @"\b(special|sponsored|partner|recommended|featured|promotional|bonus)\s+offers?\b",
            @"\bwhen\s+you\s+click\s+[""'«]?accept[""'»]?,\s+you\s+agree\s+to\s+the\s+installation\s+of\b",
            @"\bby\s+clicking\s+[""'«]?(accept|agree|install|next)[""'»]?,\s+you\s+agree\s+to\s+(install|the\s+installation\s+of)\b",
            @"дополнительн\w*\s+предложени|специальн\w*\s+предложени|партн[её]рск\w*\s+предложени|рекламн\w*\s+предложени",
            @"\boptionales?\s+angebot|\boffre\s+optionnelle|\boferta\s+opcional|\boferta\s+dodatkowa"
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
                    @"\Program Files (x86)\Yandex\",
                    @"\ProgramData\Yandex\"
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
