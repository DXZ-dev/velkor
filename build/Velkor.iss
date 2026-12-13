; Instalador de Velkor (Inno Setup 6). Lo compila build\publish.ps1:
;   ISCC.exe /DAppVersion=0.1.0 /DArtifacts=<carpeta con win-x64, win-x86, win-arm64> build\Velkor.iss
; Un solo instalador para las tres versiones: copia solo la que corresponde a tu Windows.
; Al desinstalar, Velkor deshace antes todos sus cambios en Windows (Velkor.exe --uninstall).

#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#ifndef Artifacts
  #define Artifacts "..\artifacts"
#endif

[Setup]
; No cambiar nunca: Windows usa este id para saber que es la misma app al actualizar o desinstalar.
AppId={{58F37698-2CAC-42E2-AFD7-4D44B7DF3323}
AppName=Velkor
AppVersion={#AppVersion}
AppVerName=Velkor {#AppVersion}
AppPublisher=Velkor
DefaultDirName={autopf}\Velkor
DefaultGroupName=Velkor
DisableProgramGroupPage=yes
PrivilegesRequired=admin
MinVersion=10.0.14393
ArchitecturesAllowed=x86compatible x64compatible arm64
ArchitecturesInstallIn64BitMode=x64compatible arm64
; Velkor abierto (o en la bandeja): se pide cerrarlo antes de instalar o desinstalar.
AppMutex=Velkor.SingleInstance
CloseApplications=yes
SetupIconFile=..\src\Velkor.App\Assets\Velkor.ico
UninstallDisplayIcon={app}\Velkor.exe
UninstallDisplayName=Velkor
WizardStyle=modern
Compression=lzma2/ultra64
SolidCompression=no
LZMAUseSeparateProcess=yes
OutputDir={#Artifacts}\instalador
OutputBaseFilename=Velkor-Setup-{#AppVersion}
VersionInfoVersion={#AppVersion}
VersionInfoProductName=Velkor

[Languages]
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "Crear un acceso en el escritorio"; GroupDescription: "Accesos:"; Flags: unchecked

[Files]
; ARM64 nativo; x64 en PCs de 64 bits; x86 en Windows de 32 bits.
Source: "{#Artifacts}\win-arm64\Velkor.exe"; DestDir: "{app}"; Check: IsArm64; Flags: ignoreversion
Source: "{#Artifacts}\win-x64\Velkor.exe"; DestDir: "{app}"; Check: IsX64OS; Flags: ignoreversion
Source: "{#Artifacts}\win-x86\Velkor.exe"; DestDir: "{app}"; Check: IsX86Only; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Velkor"; Filename: "{app}\Velkor.exe"
Name: "{autodesktop}\Velkor"; Filename: "{app}\Velkor.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Velkor.exe"; Description: "Abrir Velkor ahora"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Primero se deshace todo lo que Velkor cambió en Windows (DNS, red, energía, apps…) y se quita su inicio automático.
Filename: "{app}\Velkor.exe"; Parameters: "--uninstall"; Flags: runhidden waituntilterminated; RunOnceId: "VelkorDeshacer"

[Code]
function IsX86Only: Boolean;
begin
  Result := not IsArm64 and not IsX64OS;
end;
