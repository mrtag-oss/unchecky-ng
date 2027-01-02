; UncheckyNG — Inno Setup 6 Installer Script
; Native Win32 installer with automatic Microsoft .NET 10 Desktop Runtime (x64)
; detection & official download, 23-language Inno Setup localization (plus auto-detection
; for all 32 UncheckyNG app languages), and clean uninstall.

#ifndef MyAppVersion
  #define MyAppVersion "1.0.9"
#endif

#define MyAppName "UncheckyNG"
#define MyAppPublisher "UncheckyNG"
#define MyAppURL "https://github.com/mrtag-oss/unchecky-ng"
#define MyAppExeName "UncheckyNG.exe"
#define DotNet10Url "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe"

[Setup]
AppId={{8E9B7D4C-4B3A-4C91-9A77-2B6E4F1D8C10}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableDirPage=auto
DirExistsWarning=no
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
OutputDir=..\release
OutputBaseFilename=UncheckyNG_Setup
SetupIconFile=..\src\UncheckyNG.App\Assets\uncheckyng.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
Compression=none
SolidCompression=no
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
ShowLanguageDialog=auto
VersionInfoVersion={#MyAppVersion}.0
VersionInfoProductName={#MyAppName}
VersionInfoDescription={#MyAppName} Setup

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "bulgarian"; MessagesFile: "compiler:Languages\Bulgarian.isl"
Name: "catalan"; MessagesFile: "compiler:Languages\Catalan.isl"
Name: "czech"; MessagesFile: "compiler:Languages\Czech.isl"
Name: "danish"; MessagesFile: "compiler:Languages\Danish.isl"
Name: "dutch"; MessagesFile: "compiler:Languages\Dutch.isl"
Name: "finnish"; MessagesFile: "compiler:Languages\Finnish.isl"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "hebrew"; MessagesFile: "compiler:Languages\Hebrew.isl"
Name: "hungarian"; MessagesFile: "compiler:Languages\Hungarian.isl"
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"
Name: "korean"; MessagesFile: "compiler:Languages\Korean.isl"
Name: "norwegian"; MessagesFile: "compiler:Languages\Norwegian.isl"
Name: "polish"; MessagesFile: "compiler:Languages\Polish.isl"
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "portuguese"; MessagesFile: "compiler:Languages\Portuguese.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "swedish"; MessagesFile: "compiler:Languages\Swedish.isl"
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "ukrainian"; MessagesFile: "compiler:Languages\Ukrainian.isl"

[CustomMessages]
; English (default fallback)
english.TaskDesktop=Create a desktop shortcut
english.TaskAutostart=Start with Windows (elevated logon task, no UAC prompt)
english.TaskHosts=Apply adware CDN block in hosts file (37 domains)
english.TaskCleanSysBlocks=Remove legacy Windows Yandex / MAX system blocks
english.LaunchApp=Launch UncheckyNG
english.DotNetDownloadTitle=Installing .NET 10 Desktop Runtime
english.DotNetDownloadDesc=UncheckyNG requires Microsoft .NET 10 Desktop Runtime (x64). Downloading official installer from Microsoft...
english.DotNetInstalling=Installing Microsoft .NET 10 Desktop Runtime (x64)... Please wait.
english.DotNetDownloadFailed=Failed to download Microsoft .NET 10 Desktop Runtime (x64). Please check your internet connection or install it manually from https://dotnet.microsoft.com/download/dotnet/10.0
english.DotNetInstallFailed=Microsoft .NET 10 Desktop Runtime (x64) installation failed (exit code %1). Please install it manually from https://dotnet.microsoft.com/download/dotnet/10.0
english.RemoveUserDataPrompt=Also remove saved UncheckyNG settings, rules.json, and activity log (%LocalAppData%\UncheckyNG)?

; Bulgarian
bulgarian.TaskDesktop=Създай пряк път на работния плот
bulgarian.TaskAutostart=Стартирай с Windows (с администраторски права, без UAC)
bulgarian.TaskHosts=Приложи блок на рекламни CDN във файла hosts (37 домейна)
bulgarian.TaskCleanSysBlocks=Премахни стари системни блокирания на Windows (Yandex / MAX)
bulgarian.LaunchApp=Стартирай UncheckyNG
bulgarian.DotNetDownloadTitle=Инсталиране на .NET 10 Desktop Runtime
bulgarian.DotNetDownloadDesc=UncheckyNG изисква Microsoft .NET 10 Desktop Runtime (x64). Изтегляне на официалния инсталатор от Microsoft...
bulgarian.DotNetInstalling=Инсталиране на Microsoft .NET 10 Desktop Runtime (x64)... Моля, изчакайте.
bulgarian.DotNetDownloadFailed=Неуспешно изтегляне на Microsoft .NET 10 Desktop Runtime (x64). Проверете интернет връзката или го инсталирайте ръчно от https://dotnet.microsoft.com/download/dotnet/10.0
bulgarian.DotNetInstallFailed=Инсталирането на Microsoft .NET 10 Desktop Runtime (x64) не бе успешно (код %1). Инсталирайте го ръчно от https://dotnet.microsoft.com/download/dotnet/10.0
bulgarian.RemoveUserDataPrompt=Да се изтрият ли и запазените настройки на UncheckyNG, rules.json и дневникът (%LocalAppData%\UncheckyNG)?

; Catalan
catalan.TaskDesktop=Crea una drecera a l'escriptori
catalan.TaskAutostart=Inicia amb Windows (amb privilegis d'administrador, sense UAC)
catalan.TaskHosts=Aplica el bloqueig de CDN publicitaris al fitxer hosts (37 dominis)
catalan.TaskCleanSysBlocks=Elimina els bloquejos antics del sistema Windows (Yandex / MAX)
catalan.LaunchApp=Inicia UncheckyNG
catalan.DotNetDownloadTitle=Instal·lant .NET 10 Desktop Runtime
catalan.DotNetDownloadDesc=UncheckyNG requereix Microsoft .NET 10 Desktop Runtime (x64). S'està baixant l'instal·lador oficial de Microsoft...
catalan.DotNetInstalling=S'està instal·lant Microsoft .NET 10 Desktop Runtime (x64)... Espereu.
catalan.DotNetDownloadFailed=No s'ha pogut baixar Microsoft .NET 10 Desktop Runtime (x64). Comproveu la connexió o instal·leu-lo manualment des de https://dotnet.microsoft.com/download/dotnet/10.0
catalan.DotNetInstallFailed=Ha fallat la instal·lació de Microsoft .NET 10 Desktop Runtime (x64) (codi %1). Instal·leu-lo manualment des de https://dotnet.microsoft.com/download/dotnet/10.0
catalan.RemoveUserDataPrompt=Voleu eliminar també la configuració desada d'UncheckyNG, rules.json i el registre (%LocalAppData%\UncheckyNG)?

; Czech
czech.TaskDesktop=Vytvořit zástupce na ploše
czech.TaskAutostart=Spouštět se systémem Windows (s právy správce, bez UAC)
czech.TaskHosts=Použít blokování reklamních CDN v souboru hosts (37 domén)
czech.TaskCleanSysBlocks=Odebrat staré systémové blokace Windows (Yandex / MAX)
czech.LaunchApp=Spustit UncheckyNG
czech.DotNetDownloadTitle=Instalace .NET 10 Desktop Runtime
czech.DotNetDownloadDesc=UncheckyNG vyžaduje Microsoft .NET 10 Desktop Runtime (x64). Stahování oficiálního instalátoru od Microsoftu...
czech.DotNetInstalling=Instalace Microsoft .NET 10 Desktop Runtime (x64)... Počkejte prosím.
czech.DotNetDownloadFailed=Nepodařilo se stáhnout Microsoft .NET 10 Desktop Runtime (x64). Zkontrolujte připojení k internetu nebo jej nainstalujte ručně z https://dotnet.microsoft.com/download/dotnet/10.0
czech.DotNetInstallFailed=Instalace Microsoft .NET 10 Desktop Runtime (x64) selhala (kód %1). Nainstalujte jej ručně z https://dotnet.microsoft.com/download/dotnet/10.0
czech.RemoveUserDataPrompt=Odstranit také uložená nastavení UncheckyNG, rules.json a protokol (%LocalAppData%\UncheckyNG)?

; Danish
danish.TaskDesktop=Opret en genvej på skrivebordet
danish.TaskAutostart=Start med Windows (forhøjet opgave uden UAC-prompt)
danish.TaskHosts=Anvend adware-CDN-blokering i hosts-filen (37 domæner)
danish.TaskCleanSysBlocks=Fjern ældre Windows-systemblokeringer (Yandex / MAX)
danish.LaunchApp=Start UncheckyNG
danish.DotNetDownloadTitle=Installerer .NET 10 Desktop Runtime
danish.DotNetDownloadDesc=UncheckyNG kræver Microsoft .NET 10 Desktop Runtime (x64). Henter officielt installationsprogram fra Microsoft...
danish.DotNetInstalling=Installerer Microsoft .NET 10 Desktop Runtime (x64)... Vent venligst.
danish.DotNetDownloadFailed=Kunne ikke hente Microsoft .NET 10 Desktop Runtime (x64). Kontroller din internetforbindelse eller installer det manuelt fra https://dotnet.microsoft.com/download/dotnet/10.0
danish.DotNetInstallFailed=Installation af Microsoft .NET 10 Desktop Runtime (x64) mislykkedes (kode %1). Installer det manuelt fra https://dotnet.microsoft.com/download/dotnet/10.0
danish.RemoveUserDataPrompt=Fjern også gemte UncheckyNG-indstillinger, rules.json og logfil (%LocalAppData%\UncheckyNG)?

; Dutch
dutch.TaskDesktop=Bureaubladsnelkoppeling maken
dutch.TaskAutostart=Starten met Windows (met administratorrechten, zonder UAC-melding)
dutch.TaskHosts=Adware-CDN-blokkering toepassen in hosts-bestand (37 domeinen)
dutch.TaskCleanSysBlocks=Oude Windows-systeemblokkeringen verwijderen (Yandex / MAX)
dutch.LaunchApp=UncheckyNG starten
dutch.DotNetDownloadTitle=.NET 10 Desktop Runtime installeren
dutch.DotNetDownloadDesc=UncheckyNG vereist Microsoft .NET 10 Desktop Runtime (x64). Officieel installatieprogramma van Microsoft downloaden...
dutch.DotNetInstalling=Microsoft .NET 10 Desktop Runtime (x64) installeren... Een ogenblik geduld.
dutch.DotNetDownloadFailed=Kan Microsoft .NET 10 Desktop Runtime (x64) niet downloaden. Controleer uw internetverbinding of installeer het handmatig via https://dotnet.microsoft.com/download/dotnet/10.0
dutch.DotNetInstallFailed=Installatie van Microsoft .NET 10 Desktop Runtime (x64) mislukt (code %1). Installeer het handmatig via https://dotnet.microsoft.com/download/dotnet/10.0
dutch.RemoveUserDataPrompt=Ook opgeslagen UncheckyNG-instellingen, rules.json en logboek (%LocalAppData%\UncheckyNG) verwijderen?

; Finnish
finnish.TaskDesktop=Luo työpöydän pikakuvake
finnish.TaskAutostart=Käynnistä Windowsin mukana (järjestelmänvalvojana, ilman UAC-kehotetta)
finnish.TaskHosts=Ota mainos-CDN-esto käyttöön hosts-tiedostossa (37 verkkotunnusta)
finnish.TaskCleanSysBlocks=Poista vanhat Windows-järjestelmäestot (Yandex / MAX)
finnish.LaunchApp=Käynnistä UncheckyNG
finnish.DotNetDownloadTitle=Asennetaan .NET 10 Desktop Runtime
finnish.DotNetDownloadDesc=UncheckyNG vaatii Microsoft .NET 10 Desktop Runtime (x64) -paketin. Ladataan virallista asennusohjelmaa Microsoftilta...
finnish.DotNetInstalling=Asennetaan Microsoft .NET 10 Desktop Runtime (x64)... Odota hetki.
finnish.DotNetDownloadFailed=Microsoft .NET 10 Desktop Runtime (x64) -lataus epäonnistui. Tarkista internetyhteys tai asenna se käsin osoitteesta https://dotnet.microsoft.com/download/dotnet/10.0
finnish.DotNetInstallFailed=Microsoft .NET 10 Desktop Runtime (x64) -asennus epäonnistui (koodi %1). Asenna se käsin osoitteesta https://dotnet.microsoft.com/download/dotnet/10.0
finnish.RemoveUserDataPrompt=Poistetaanko myös tallennetut UncheckyNG-asetukset, rules.json ja loki (%LocalAppData%\UncheckyNG)?

; French
french.TaskDesktop=Créer un raccourci sur le bureau
french.TaskAutostart=Démarrer avec Windows (tâche élevée, sans invite UAC)
french.TaskHosts=Appliquer le blocage des CDN publicitaires dans hosts (37 domaines)
french.TaskCleanSysBlocks=Supprimer les anciens blocages système Windows (Yandex / MAX)
french.LaunchApp=Lancer UncheckyNG
french.DotNetDownloadTitle=Installation de .NET 10 Desktop Runtime
french.DotNetDownloadDesc=UncheckyNG nécessite Microsoft .NET 10 Desktop Runtime (x64). Téléchargement de l'installateur officiel depuis Microsoft...
french.DotNetInstalling=Installation de Microsoft .NET 10 Desktop Runtime (x64)... Veuillez patienter.
french.DotNetDownloadFailed=Échec du téléchargement de Microsoft .NET 10 Desktop Runtime (x64). Vérifiez votre connexion Internet ou installez-le manuellement depuis https://dotnet.microsoft.com/download/dotnet/10.0
french.DotNetInstallFailed=L'installation de Microsoft .NET 10 Desktop Runtime (x64) a échoué (code %1). Veuillez l'installer manuellement depuis https://dotnet.microsoft.com/download/dotnet/10.0
french.RemoveUserDataPrompt=Supprimer également les paramètres UncheckyNG, rules.json et le journal (%LocalAppData%\UncheckyNG) ?

; German
german.TaskDesktop=Desktopverknüpfung erstellen
german.TaskAutostart=Mit Windows starten (als Administrator, ohne UAC-Abfrage)
german.TaskHosts=Adware-CDN-Sperre in der hosts-Datei anwenden (37 Domains)
german.TaskCleanSysBlocks=Alte Windows-Systemsperren entfernen (Yandex / MAX)
german.LaunchApp=UncheckyNG starten
german.DotNetDownloadTitle=.NET 10 Desktop Runtime wird installiert
german.DotNetDownloadDesc=UncheckyNG benötigt Microsoft .NET 10 Desktop Runtime (x64). Offizielles Installationsprogramm von Microsoft wird heruntergeladen...
german.DotNetInstalling=Microsoft .NET 10 Desktop Runtime (x64) wird installiert... Bitte warten.
german.DotNetDownloadFailed=Fehler beim Herunterladen von Microsoft .NET 10 Desktop Runtime (x64). Prüfen Sie Ihre Internetverbindung oder installieren Sie es manuell unter https://dotnet.microsoft.com/download/dotnet/10.0
german.DotNetInstallFailed=Installation von Microsoft .NET 10 Desktop Runtime (x64) fehlgeschlagen (Code %1). Installieren Sie es manuell unter https://dotnet.microsoft.com/download/dotnet/10.0
german.RemoveUserDataPrompt=Gespeicherte UncheckyNG-Einstellungen, rules.json und Protokoll (%LocalAppData%\UncheckyNG) ebenfalls entfernen?

; Hebrew
hebrew.TaskDesktop=צור קיצור דרך בשולחן העבודה
hebrew.TaskAutostart=הפעל עם Windows (הרשאות מנהל, ללא בקשת UAC)
hebrew.TaskHosts=החל חסימת שרתי פרסומות בקובץ hosts (37 דומיינים)
hebrew.TaskCleanSysBlocks=הסר חסימות מערכת ישנות של Windows (Yandex / MAX)
hebrew.LaunchApp=הפעל את UncheckyNG
hebrew.DotNetDownloadTitle=מתקין את .NET 10 Desktop Runtime
hebrew.DotNetDownloadDesc=UncheckyNG דורש את Microsoft .NET 10 Desktop Runtime (x64). מוריד מתקין רשמי מ-Microsoft...
hebrew.DotNetInstalling=מתקין את Microsoft .NET 10 Desktop Runtime (x64)... אנא המתן.
hebrew.DotNetDownloadFailed=הורדת Microsoft .NET 10 Desktop Runtime (x64) נכשלה. בדוק את חיבור האינטרנט או התקן ידנית מכתובת https://dotnet.microsoft.com/download/dotnet/10.0
hebrew.DotNetInstallFailed=התקנת Microsoft .NET 10 Desktop Runtime (x64) נכשלה (קוד %1). התקן ידנית מכתובת https://dotnet.microsoft.com/download/dotnet/10.0
hebrew.RemoveUserDataPrompt=האם להסיר גם את ההגדרות השמורות של UncheckyNG, את rules.json ואת היומן (%LocalAppData%\UncheckyNG)?

; Hungarian
hungarian.TaskDesktop=Asztali parancsikon létrehozása
hungarian.TaskAutostart=Indítás a Windows rendszerrel (rendszergazdaként, UAC nélkül)
hungarian.TaskHosts=Reklám CDN blokk alkalmazása a hosts fájlban (37 domain)
hungarian.TaskCleanSysBlocks=Régi Windows rendszerblokkok eltávolítása (Yandex / MAX)
hungarian.LaunchApp=UncheckyNG indítása
hungarian.DotNetDownloadTitle=.NET 10 Desktop Runtime telepítése
hungarian.DotNetDownloadDesc=Az UncheckyNG futtatásához Microsoft .NET 10 Desktop Runtime (x64) szükséges. Hivatalos telepítő letöltése a Microsofttól...
hungarian.DotNetInstalling=Microsoft .NET 10 Desktop Runtime (x64) telepítése... Kérjük, várjon.
hungarian.DotNetDownloadFailed=Nem sikerült letölteni a Microsoft .NET 10 Desktop Runtime (x64) csomagot. Ellenőrizze az internetkapcsolatot vagy telepítse kézzel: https://dotnet.microsoft.com/download/dotnet/10.0
hungarian.DotNetInstallFailed=A Microsoft .NET 10 Desktop Runtime (x64) telepítése sikertelen (kód: %1). Telepítse kézzel: https://dotnet.microsoft.com/download/dotnet/10.0
hungarian.RemoveUserDataPrompt=Eltávolítja a mentett UncheckyNG beállításokat, a rules.json fájlt és a naplót is (%LocalAppData%\UncheckyNG)?

; Italian
italian.TaskDesktop=Crea un collegamento sul desktop
italian.TaskAutostart=Avvia con Windows (come amministratore, senza avviso UAC)
italian.TaskHosts=Applica il blocco CDN pubblicitari nel file hosts (37 domini)
italian.TaskCleanSysBlocks=Rimuovi i vecchi blocchi di sistema Windows (Yandex / MAX)
italian.LaunchApp=Avvia UncheckyNG
italian.DotNetDownloadTitle=Installazione di .NET 10 Desktop Runtime
italian.DotNetDownloadDesc=UncheckyNG richiede Microsoft .NET 10 Desktop Runtime (x64). Download del programma di installazione ufficiale da Microsoft...
italian.DotNetInstalling=Installazione di Microsoft .NET 10 Desktop Runtime (x64)... Attendere.
italian.DotNetDownloadFailed=Impossibile scaricare Microsoft .NET 10 Desktop Runtime (x64). Controlla la connessione o installalo manualmente da https://dotnet.microsoft.com/download/dotnet/10.0
italian.DotNetInstallFailed=Installazione di Microsoft .NET 10 Desktop Runtime (x64) non riuscita (codice %1). Installalo manualmente da https://dotnet.microsoft.com/download/dotnet/10.0
italian.RemoveUserDataPrompt=Rimuovere anche le impostazioni salvate di UncheckyNG, rules.json e il registro (%LocalAppData%\UncheckyNG)?

; Japanese
japanese.TaskDesktop=デスクトップにショートカットを作成
japanese.TaskAutostart=Windows 起動時に自動起動 (管理者権限・UACプロンプトなし)
japanese.TaskHosts=hosts ファイルでアドウェア CDN をブロック (37 ドメイン)
japanese.TaskCleanSysBlocks=古い Windows システムブロックを削除 (Yandex / MAX)
japanese.LaunchApp=UncheckyNG を起動
japanese.DotNetDownloadTitle=.NET 10 Desktop Runtime のインストール
japanese.DotNetDownloadDesc=UncheckyNG には Microsoft .NET 10 Desktop Runtime (x64) が必要です。Microsoft 公式インストーラーをダウンロードしています...
japanese.DotNetInstalling=Microsoft .NET 10 Desktop Runtime (x64) をインストールしています... しばらくお待ちください。
japanese.DotNetDownloadFailed=Microsoft .NET 10 Desktop Runtime (x64) のダウンロードに失敗しました。インターネット接続を確認するか、https://dotnet.microsoft.com/download/dotnet/10.0 から手動でインストールしてください。
japanese.DotNetInstallFailed=Microsoft .NET 10 Desktop Runtime (x64) のインストールに失敗しました (終了コード %1)。https://dotnet.microsoft.com/download/dotnet/10.0 から手動でインストールしてください。
japanese.RemoveUserDataPrompt=保存されている UncheckyNG の設定、rules.json、ログ (%LocalAppData%\UncheckyNG) も削除しますか？

; Korean
korean.TaskDesktop=바탕 화면에 바로 가기 만들기
korean.TaskAutostart=Windows 시작 시 자동 실행 (관리자 권한, UAC 창 없음)
korean.TaskHosts=hosts 파일에 애드웨어 CDN 차단 적용 (37개 도메인)
korean.TaskCleanSysBlocks=이전 Windows 시스템 차단 제거 (Yandex / MAX)
korean.LaunchApp=UncheckyNG 실행
korean.DotNetDownloadTitle=.NET 10 Desktop Runtime 설치 중
korean.DotNetDownloadDesc=UncheckyNG를 실행하려면 Microsoft .NET 10 Desktop Runtime (x64)이 필요합니다. Microsoft 공식 설치 프로그램을 다운로드하는 중...
korean.DotNetInstalling=Microsoft .NET 10 Desktop Runtime (x64) 설치 중... 잠시 기다려 주세요.
korean.DotNetDownloadFailed=Microsoft .NET 10 Desktop Runtime (x64) 다운로드에 실패했습니다. 인터넷 연결을 확인하거나 https://dotnet.microsoft.com/download/dotnet/10.0 에서 수동으로 설치하세요.
korean.DotNetInstallFailed=Microsoft .NET 10 Desktop Runtime (x64) 설치에 실패했습니다 (종료 코드 %1). https://dotnet.microsoft.com/download/dotnet/10.0 에서 수동으로 설치하세요.
korean.RemoveUserDataPrompt=저장된 UncheckyNG 설정, rules.json 및 로그 (%LocalAppData%\UncheckyNG)도 함께 삭제하시겠습니까?

; Norwegian (Bokmål)
norwegian.TaskDesktop=Opprett snarvei på skrivebordet
norwegian.TaskAutostart=Start med Windows (som administrator, uten UAC-spørsmål)
norwegian.TaskHosts=Aktiver adware-CDN-blokkering i hosts-filen (37 domener)
norwegian.TaskCleanSysBlocks=Fjern gamle Windows-systemblokkeringer (Yandex / MAX)
norwegian.LaunchApp=Start UncheckyNG
norwegian.DotNetDownloadTitle=Installerer .NET 10 Desktop Runtime
norwegian.DotNetDownloadDesc=UncheckyNG krever Microsoft .NET 10 Desktop Runtime (x64). Laster ned offisielt installasjonsprogram fra Microsoft...
norwegian.DotNetInstalling=Installerer Microsoft .NET 10 Desktop Runtime (x64)... Vennligst vent.
norwegian.DotNetDownloadFailed=Kunne ikke laste ned Microsoft .NET 10 Desktop Runtime (x64). Sjekk internettforbindelsen eller installer det manuelt fra https://dotnet.microsoft.com/download/dotnet/10.0
norwegian.DotNetInstallFailed=Installasjon av Microsoft .NET 10 Desktop Runtime (x64) mislyktes (kode %1). Installer det manuelt fra https://dotnet.microsoft.com/download/dotnet/10.0
norwegian.RemoveUserDataPrompt=Fjern også lagrede UncheckyNG-innstillinger, rules.json og logg (%LocalAppData%\UncheckyNG)?

; Polish
polish.TaskDesktop=Utwórz skrót na pulpicie
polish.TaskAutostart=Uruchamiaj wraz z Windows (z uprawnieniami administratora, bez UAC)
polish.TaskHosts=Zastosuj blokadę reklamowych CDN w pliku hosts (37 domen)
polish.TaskCleanSysBlocks=Usuń stare systemowe blokady Windows (Yandex / MAX)
polish.LaunchApp=Uruchom UncheckyNG
polish.DotNetDownloadTitle=Instalowanie .NET 10 Desktop Runtime
polish.DotNetDownloadDesc=UncheckyNG wymaga Microsoft .NET 10 Desktop Runtime (x64). Pobieranie oficjalnego instalatora z serwerów Microsoft...
polish.DotNetInstalling=Instalowanie Microsoft .NET 10 Desktop Runtime (x64)... Proszę czekać.
polish.DotNetDownloadFailed=Nie udało się pobrać Microsoft .NET 10 Desktop Runtime (x64). Sprawdź połączenie z internetem lub zainstaluj go ręcznie ze strony https://dotnet.microsoft.com/download/dotnet/10.0
polish.DotNetInstallFailed=Instalacja Microsoft .NET 10 Desktop Runtime (x64) nie powiodła się (kod %1). Zainstaluj go ręcznie ze strony https://dotnet.microsoft.com/download/dotnet/10.0
polish.RemoveUserDataPrompt=Usunąć również zapisane ustawienia UncheckyNG, rules.json oraz dziennik (%LocalAppData%\UncheckyNG)?

; Portuguese (Brazil)
brazilianportuguese.TaskDesktop=Criar atalho na área de trabalho
brazilianportuguese.TaskAutostart=Iniciar com o Windows (como administrador, sem aviso do UAC)
brazilianportuguese.TaskHosts=Aplicar bloqueio de CDNs de adware no arquivo hosts (37 domínios)
brazilianportuguese.TaskCleanSysBlocks=Remover bloqueios antigos do sistema Windows (Yandex / MAX)
brazilianportuguese.LaunchApp=Iniciar UncheckyNG
brazilianportuguese.DotNetDownloadTitle=Instalando .NET 10 Desktop Runtime
brazilianportuguese.DotNetDownloadDesc=O UncheckyNG requer o Microsoft .NET 10 Desktop Runtime (x64). Baixando o instalador oficial da Microsoft...
brazilianportuguese.DotNetInstalling=Instalando Microsoft .NET 10 Desktop Runtime (x64)... Aguarde.
brazilianportuguese.DotNetDownloadFailed=Falha ao baixar o Microsoft .NET 10 Desktop Runtime (x64). Verifique sua conexão ou instale manualmente em https://dotnet.microsoft.com/download/dotnet/10.0
brazilianportuguese.DotNetInstallFailed=A instalação do Microsoft .NET 10 Desktop Runtime (x64) falhou (código %1). Instale manualmente em https://dotnet.microsoft.com/download/dotnet/10.0
brazilianportuguese.RemoveUserDataPrompt=Remover também as configurações salvas do UncheckyNG, rules.json e registro (%LocalAppData%\UncheckyNG)?

; Portuguese (Portugal)
portuguese.TaskDesktop=Criar atalho no ambiente de trabalho
portuguese.TaskAutostart=Iniciar com o Windows (como administrador, sem pedido UAC)
portuguese.TaskHosts=Aplicar bloqueio de CDNs de adware no ficheiro hosts (37 domínios)
portuguese.TaskCleanSysBlocks=Remover bloqueios antigos do sistema Windows (Yandex / MAX)
portuguese.LaunchApp=Iniciar UncheckyNG
portuguese.DotNetDownloadTitle=A instalar .NET 10 Desktop Runtime
portuguese.DotNetDownloadDesc=O UncheckyNG requer o Microsoft .NET 10 Desktop Runtime (x64). A transferir o instalador oficial da Microsoft...
portuguese.DotNetInstalling=A instalar Microsoft .NET 10 Desktop Runtime (x64)... Aguarde.
portuguese.DotNetDownloadFailed=Falha ao transferir o Microsoft .NET 10 Desktop Runtime (x64). Verifique a ligação à Internet ou instale manualmente em https://dotnet.microsoft.com/download/dotnet/10.0
portuguese.DotNetInstallFailed=A instalação do Microsoft .NET 10 Desktop Runtime (x64) falhou (código %1). Instale manualmente em https://dotnet.microsoft.com/download/dotnet/10.0
portuguese.RemoveUserDataPrompt=Remover também as definições guardadas do UncheckyNG, rules.json e registo (%LocalAppData%\UncheckyNG)?

; Russian
russian.TaskDesktop=Создать ярлык на рабочем столе
russian.TaskAutostart=Запускать вместе с Windows (с правами администратора, без UAC)
russian.TaskHosts=Применить блок рекламных CDN в файле hosts (37 доменов)
russian.TaskCleanSysBlocks=Убрать старые системные блокировки Windows (Yandex / MAX)
russian.LaunchApp=Запустить UncheckyNG
russian.DotNetDownloadTitle=Установка .NET 10 Desktop Runtime
russian.DotNetDownloadDesc=Для работы UncheckyNG требуется Microsoft .NET 10 Desktop Runtime (x64). Загрузка официального установщика с сервера Microsoft...
russian.DotNetInstalling=Установка Microsoft .NET 10 Desktop Runtime (x64)... Пожалуйста, подождите.
russian.DotNetDownloadFailed=Не удалось загрузить Microsoft .NET 10 Desktop Runtime (x64). Проверьте подключение к Интернету или установите его вручную с https://dotnet.microsoft.com/download/dotnet/10.0
russian.DotNetInstallFailed=Не удалось установить Microsoft .NET 10 Desktop Runtime (x64) (код %1). Установите его вручную с https://dotnet.microsoft.com/download/dotnet/10.0
russian.RemoveUserDataPrompt=Также удалить сохранённые настройки UncheckyNG, rules.json и журнал событий (%LocalAppData%\UncheckyNG)?

; Spanish
spanish.TaskDesktop=Crear un acceso directo en el escritorio
spanish.TaskAutostart=Iniciar con Windows (como administrador, sin aviso de UAC)
spanish.TaskHosts=Aplicar bloqueo de CDN de adware en el archivo hosts (37 dominios)
spanish.TaskCleanSysBlocks=Quitar bloqueos antiguos del sistema Windows (Yandex / MAX)
spanish.LaunchApp=Iniciar UncheckyNG
spanish.DotNetDownloadTitle=Instalando .NET 10 Desktop Runtime
spanish.DotNetDownloadDesc=UncheckyNG requiere Microsoft .NET 10 Desktop Runtime (x64). Descargando el instalador oficial de Microsoft...
spanish.DotNetInstalling=Instalando Microsoft .NET 10 Desktop Runtime (x64)... Por favor, espere.
spanish.DotNetDownloadFailed=No se pudo descargar Microsoft .NET 10 Desktop Runtime (x64). Verifique su conexión o instálelo manualmente desde https://dotnet.microsoft.com/download/dotnet/10.0
spanish.DotNetInstallFailed=Error al instalar Microsoft .NET 10 Desktop Runtime (x64) (código %1). Instálelo manualmente desde https://dotnet.microsoft.com/download/dotnet/10.0
spanish.RemoveUserDataPrompt=¿Eliminar también la configuración guardada de UncheckyNG, rules.json y el registro (%LocalAppData%\UncheckyNG)?

; Swedish
swedish.TaskDesktop=Skapa en genväg på skrivbordet
swedish.TaskAutostart=Starta med Windows (som administratör, utan UAC-fråga)
swedish.TaskHosts=Tillämpa adware-CDN-blockering i hosts-filen (37 domäner)
swedish.TaskCleanSysBlocks=Ta bort äldre Windows-systemblockeringar (Yandex / MAX)
swedish.LaunchApp=Starta UncheckyNG
swedish.DotNetDownloadTitle=Installerar .NET 10 Desktop Runtime
swedish.DotNetDownloadDesc=UncheckyNG kräver Microsoft .NET 10 Desktop Runtime (x64). Laddar ned officiellt installationsprogram från Microsoft...
swedish.DotNetInstalling=Installerar Microsoft .NET 10 Desktop Runtime (x64)... Vänta.
swedish.DotNetDownloadFailed=Kunde inte ladda ned Microsoft .NET 10 Desktop Runtime (x64). Kontrollera internetanslutningen eller installera det manuellt från https://dotnet.microsoft.com/download/dotnet/10.0
swedish.DotNetInstallFailed=Installationen av Microsoft .NET 10 Desktop Runtime (x64) misslyckades (kod %1). Installera det manuellt från https://dotnet.microsoft.com/download/dotnet/10.0
swedish.RemoveUserDataPrompt=Ta även bort sparade UncheckyNG-inställningar, rules.json och logg (%LocalAppData%\UncheckyNG)?

; Turkish
turkish.TaskDesktop=Masaüstü kısayolu oluştur
turkish.TaskAutostart=Windows ile başlat (yönetici olarak, UAC istemi olmadan)
turkish.TaskHosts=hosts dosyasında reklam CDN engelini uygula (37 alan adı)
turkish.TaskCleanSysBlocks=Eski Windows sistem engellerini kaldır (Yandex / MAX)
turkish.LaunchApp=UncheckyNG'yi Başlat
turkish.DotNetDownloadTitle=.NET 10 Desktop Runtime Kuruluyor
turkish.DotNetDownloadDesc=UncheckyNG için Microsoft .NET 10 Desktop Runtime (x64) gereklidir. Resmi Microsoft kurulumu indiriliyor...
turkish.DotNetInstalling=Microsoft .NET 10 Desktop Runtime (x64) kuruluyor... Lütfen bekleyin.
turkish.DotNetDownloadFailed=Microsoft .NET 10 Desktop Runtime (x64) indirilemedi. İnternet bağlantınızı kontrol edin veya https://dotnet.microsoft.com/download/dotnet/10.0 adresinden elle kurun.
turkish.DotNetInstallFailed=Microsoft .NET 10 Desktop Runtime (x64) kurulumu başarısız oldu (kod %1). https://dotnet.microsoft.com/download/dotnet/10.0 adresinden elle kurun.
turkish.RemoveUserDataPrompt=Kayıtlı UncheckyNG ayarları, rules.json ve günlük (%LocalAppData%\UncheckyNG) de kaldırılsın mı?

; Ukrainian
ukrainian.TaskDesktop=Створити ярлик на робочому столі
ukrainian.TaskAutostart=Запускати разом із Windows (із правами адміністратора, без UAC)
ukrainian.TaskHosts=Застосувати блок рекламних CDN у файлі hosts (37 доменів)
ukrainian.TaskCleanSysBlocks=Прибрати старі системні блокування Windows (Yandex / MAX)
ukrainian.LaunchApp=Запустити UncheckyNG
ukrainian.DotNetDownloadTitle=Установлення .NET 10 Desktop Runtime
ukrainian.DotNetDownloadDesc=Для роботи UncheckyNG потрібен Microsoft .NET 10 Desktop Runtime (x64). Завантаження офіційного інсталятора з Microsoft...
ukrainian.DotNetInstalling=Установлення Microsoft .NET 10 Desktop Runtime (x64)... Будь ласка, зачекайте.
ukrainian.DotNetDownloadFailed=Не вдалося завантажити Microsoft .NET 10 Desktop Runtime (x64). Перевірте підключення до Інтернету або встановіть вручну з https://dotnet.microsoft.com/download/dotnet/10.0
ukrainian.DotNetInstallFailed=Не вдалося встановити Microsoft .NET 10 Desktop Runtime (x64) (код %1). Установіть вручну з https://dotnet.microsoft.com/download/dotnet/10.0
ukrainian.RemoveUserDataPrompt=Також видалити збережені налаштування UncheckyNG, rules.json і журнал подій (%LocalAppData%\UncheckyNG)?

[Tasks]
Name: "desktopicon"; Description: "{cm:TaskDesktop}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "autostart"; Description: "{cm:TaskAutostart}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "hostsblock"; Description: "{cm:TaskHosts}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "cleansysblocks"; Description: "{cm:TaskCleanSysBlocks}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[InstallDelete]
; Refresh NTFS filename casing when upgrading from earlier UncheckyNg builds
Type: files; Name: "{app}\UncheckyNg.exe"
Type: files; Name: "{app}\UncheckyNg.dll"
Type: files; Name: "{app}\UncheckyNg.Core.dll"
Type: files; Name: "{app}\UncheckyNg.deps.json"
Type: files; Name: "{app}\UncheckyNg.runtimeconfig.json"
Type: files; Name: "{group}\UncheckyNg.lnk"
Type: files; Name: "{autodesktop}\UncheckyNg.lnk"; Tasks: desktopicon

[Files]
Source: "..\obj\installer-payload\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Parameters: "--init-language={code:GetAppLang} --quiet"; Flags: runhidden waituntilterminated
Filename: "{app}\{#MyAppExeName}"; Parameters: "--autostart-enable --quiet"; Tasks: autostart; Flags: runhidden waituntilterminated
Filename: "{app}\{#MyAppExeName}"; Parameters: "--hosts-apply --quiet"; Tasks: hostsblock; Flags: runhidden waituntilterminated
Filename: "{app}\{#MyAppExeName}"; Parameters: "--remove-system-blocks --quiet"; Tasks: cleansysblocks; Flags: runhidden waituntilterminated
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchApp}"; Flags: nowait postinstall skipifsilent runascurrentuser

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM {#MyAppExeName}"; Flags: runhidden waituntilterminated; RunOnceId: "StopUncheckyNG"
Filename: "{app}\{#MyAppExeName}"; Parameters: "--autostart-disable --quiet"; Flags: runhidden waituntilterminated; RunOnceId: "DisableAutostart"
Filename: "{app}\{#MyAppExeName}"; Parameters: "--hosts-remove --quiet"; Flags: runhidden waituntilterminated; RunOnceId: "RemoveHostsBlock"

[Code]
const
  DotNetDownloadUrl = '{#DotNet10Url}';
  DotNetInstallerFileName = 'windowsdesktop-runtime-10-win-x64.exe';
  DotNetRegSubKey = 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App';

var
  DownloadPage: TDownloadWizardPage;
  DotNetInstalledDuringSetup: Boolean;

function GetAppLang(Param: String): String;
begin
  if ActiveLanguage = 'bulgarian' then
    Result := 'bg'
  else if ActiveLanguage = 'catalan' then
    Result := 'ca'
  else if ActiveLanguage = 'czech' then
    Result := 'cs'
  else if ActiveLanguage = 'danish' then
    Result := 'da'
  else if ActiveLanguage = 'dutch' then
    Result := 'nl'
  else if ActiveLanguage = 'finnish' then
    Result := 'fi'
  else if ActiveLanguage = 'french' then
    Result := 'fr'
  else if ActiveLanguage = 'german' then
    Result := 'de'
  else if ActiveLanguage = 'hebrew' then
    Result := 'he'
  else if ActiveLanguage = 'hungarian' then
    Result := 'hu'
  else if ActiveLanguage = 'italian' then
    Result := 'it'
  else if ActiveLanguage = 'japanese' then
    Result := 'ja'
  else if ActiveLanguage = 'korean' then
    Result := 'ko'
  else if ActiveLanguage = 'norwegian' then
    Result := 'nb'
  else if ActiveLanguage = 'polish' then
    Result := 'pl'
  else if ActiveLanguage = 'brazilianportuguese' then
    Result := 'pt-BR'
  else if ActiveLanguage = 'portuguese' then
    Result := 'pt-PT'
  else if ActiveLanguage = 'russian' then
    Result := 'ru'
  else if ActiveLanguage = 'spanish' then
    Result := 'es'
  else if ActiveLanguage = 'swedish' then
    Result := 'sv'
  else if ActiveLanguage = 'turkish' then
    Result := 'tr'
  else if ActiveLanguage = 'ukrainian' then
    Result := 'uk'
  else
    Result := 'english-fallback';
end;

function HasDotNet10InDir(const RootDir: String): Boolean;
var
  DesktopDir, CoreDir, SubDir: String;
  FindRec: TFindRec;
  HasDesktop, HasCore: Boolean;
begin
  Result := False;
  if RootDir = '' then
    Exit;

  DesktopDir := AddBackslash(RootDir) + 'shared\Microsoft.WindowsDesktop.App';
  CoreDir := AddBackslash(RootDir) + 'shared\Microsoft.NETCore.App';
  if (not DirExists(DesktopDir)) or (not DirExists(CoreDir)) then
    Exit;

  HasDesktop := False;
  if FindFirst(DesktopDir + '\10.*', FindRec) then
  begin
    try
      repeat
        if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 then
        begin
          SubDir := DesktopDir + '\' + FindRec.Name;
          if FileExists(SubDir + '\Microsoft.WindowsDesktop.App.deps.json') or
             FileExists(SubDir + '\WindowsBase.dll') or
             FileExists(SubDir + '\System.Windows.Forms.dll') then
          begin
            HasDesktop := True;
            Break;
          end;
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;

  if not HasDesktop then
    Exit;

  HasCore := False;
  if FindFirst(CoreDir + '\10.*', FindRec) then
  begin
    try
      repeat
        if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 then
        begin
          HasCore := True;
          Break;
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;

  Result := HasDesktop and HasCore;
end;

function HasDotNet10InRegistry(RootKey: Integer): Boolean;
var
  Names: TArrayOfString;
  I: Integer;
begin
  Result := False;
  if RegGetValueNames(RootKey, DotNetRegSubKey, Names) then
  begin
    for I := 0 to GetArrayLength(Names) - 1 do
    begin
      if Pos('10.', Names[I]) = 1 then
      begin
        Result := True;
        Exit;
      end;
    end;
  end;
end;

function IsDotNet10DesktopRuntimeInstalled(): Boolean;
begin
  Result :=
    HasDotNet10InDir(GetEnv('DOTNET_ROOT')) or
    HasDotNet10InDir(ExpandConstant('{commonpf64}\dotnet')) or
    HasDotNet10InRegistry(HKLM32) or
    HasDotNet10InRegistry(HKLM64);
end;

function OnDownloadProgress(const Url, FileName: String; const Progress, ProgressMax: Int64): Boolean;
begin
  Result := True;
end;

procedure InitializeWizard();
begin
  DotNetInstalledDuringSetup := False;
  DownloadPage := CreateDownloadPage(
    CustomMessage('DotNetDownloadTitle'),
    CustomMessage('DotNetDownloadDesc'),
    @OnDownloadProgress);
end;

function InstallDownloadedDotNet(const InstallerPath: String; var ExitCode: Integer): Boolean;
begin
  Result := False;
  ExitCode := -1;
  if not FileExists(InstallerPath) then
    Exit;

  if Exec(InstallerPath, '/install /quiet /norestart', '', SW_HIDE, ewWaitUntilTerminated, ExitCode) then
  begin
    // 0 = success, 3010 = reboot required, 1638 = newer version already installed
    if (ExitCode = 0) or (ExitCode = 3010) or (ExitCode = 1638) then
    begin
      Result := True;
      DotNetInstalledDuringSetup := True;
    end;
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  InstallerPath: String;
  ResultCode: Integer;
begin
  Result := True;
  if (CurPageID = wpReady) and (not IsDotNet10DesktopRuntimeInstalled()) then
  begin
    DownloadPage.Clear;
    DownloadPage.Add(DotNetDownloadUrl, DotNetInstallerFileName, '');
    DownloadPage.Show;
    try
      try
        DownloadPage.Download;
      except
        if DownloadPage.AbortedByUser then
        begin
          Result := False;
          Exit;
        end;
        SuppressibleMsgBox(
          CustomMessage('DotNetDownloadFailed') + #13#10#13#10 + GetExceptionMessage,
          mbCriticalError, MB_OK, IDOK);
        Result := False;
        Exit;
      end;

      DownloadPage.SetText(CustomMessage('DotNetInstalling'), '');
      DownloadPage.SetProgress(100, 100);
      InstallerPath := ExpandConstant('{tmp}\' + DotNetInstallerFileName);
      if not InstallDownloadedDotNet(InstallerPath, ResultCode) then
      begin
        SuppressibleMsgBox(
          FmtMessage(CustomMessage('DotNetInstallFailed'), [IntToStr(ResultCode)]),
          mbCriticalError, MB_OK, IDOK);
        Result := False;
      end;
    finally
      DownloadPage.Hide;
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
  InstallerPath: String;
begin
  Result := '';

  // Stop any running UncheckyNG instance cleanly before upgrading files.
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#MyAppExeName}', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(350);

  // Clean up legacy custom installer uninstall entry/binary if upgrading from pre-Inno version.
  RegDeleteKeyIncludingSubkeys(HKLM, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\UncheckyNG');
  if FileExists(ExpandConstant('{app}\Uninstall.exe')) then
    DeleteFile(ExpandConstant('{app}\Uninstall.exe'));

  // Also handle silent (/SILENT /VERYSILENT) installs where NextButtonClick is skipped.
  if (not DotNetInstalledDuringSetup) and (not IsDotNet10DesktopRuntimeInstalled()) then
  begin
    try
      DownloadTemporaryFile(DotNetDownloadUrl, DotNetInstallerFileName, '', @OnDownloadProgress);
    except
      Result := CustomMessage('DotNetDownloadFailed') + ' (' + GetExceptionMessage + ')';
      Exit;
    end;

    InstallerPath := ExpandConstant('{tmp}\' + DotNetInstallerFileName);
    if not InstallDownloadedDotNet(InstallerPath, ResultCode) then
    begin
      Result := FmtMessage(CustomMessage('DotNetInstallFailed'), [IntToStr(ResultCode)]);
      Exit;
    end;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  AppDataDir: String;
begin
  if (CurUninstallStep = usPostUninstall) and (not UninstallSilent) then
  begin
    AppDataDir := ExpandConstant('{localappdata}\UncheckyNG');
    if DirExists(AppDataDir) then
    begin
      if MsgBox(CustomMessage('RemoveUserDataPrompt'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
        DelTree(AppDataDir, True, True, True);
    end;
  end;
end;
