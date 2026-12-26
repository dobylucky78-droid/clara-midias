; Instalador do Clara Mídias (Inno Setup 6), no mesmo jeito do Clara Press e do Clara Studio.
; - Instala por usuário, sem pedir administrador.
; - Os acessos (cifrados) e os números coletados ficam em %LOCALAPPDATA%\ClaraMidias e não são apagados ao desinstalar nem ao atualizar.

#define Nome "Clara Mídias"
#define Versao "1.0.4"
#define Editor "Paróquia São José Operário — PASCOM"
#define Exe "ClaraMidias.exe"

[Setup]
AppId={{B4E2D9A1-6C3F-4E85-9A17-2D8F5C0B7E43}
AppName={#Nome}
AppVersion={#Versao}
AppVerName={#Nome} {#Versao}
AppPublisher={#Editor}
AppComments=As redes sociais da paróquia: números e inteligência do YouTube, Facebook e Instagram (da série MiguelAngelus)
VersionInfoVersion={#Versao}
VersionInfoDescription=Instalador do {#Nome}
DefaultDirName={autopf}\Clara Midias
DefaultGroupName={#Nome}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=.
OutputBaseFilename=Instalar Clara Midias {#Versao}
SetupIconFile=..\programa\icone.ico
UninstallDisplayIcon={app}\{#Exe}
UninstallDisplayName={#Nome}
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
CloseApplications=force
RestartApplications=no

[Languages]
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "atalho"; Description: "Criar atalho na Área de Trabalho"; GroupDescription: "Opções:"

[Files]
Source: "saida\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[InstallDelete]
Type: filesandordirs; Name: "{app}\web"

[Icons]
Name: "{group}\{#Nome}"; Filename: "{app}\{#Exe}"; Comment: "As redes sociais da paróquia"
Name: "{group}\Desinstalar o {#Nome}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#Nome}"; Filename: "{app}\{#Exe}"; Tasks: atalho

[Run]
Filename: "{app}\{#Exe}"; Description: "Abrir o {#Nome} agora"; Flags: nowait postinstall skipifsilent
Filename: "{app}\{#Exe}"; Flags: nowait postinstall skipifnotsilent

[Messages]
pt.WelcomeLabel2=Este assistente vai instalar o [name/ver] neste computador.%n%nCom ele a PASCOM acompanha os números do YouTube, do Facebook e do Instagram da paróquia e vê o que tem funcionado melhor em cada rede.%n%nNa próxima tela você escolhe se este computador é o Master (ligado às redes) ou um Cliente (lê os números do Master pela nuvem).

[Code]
// (1.0.0) Master ou Cliente: perguntado só na 1ª instalação (quem já tem o modo escolhido, ou atualiza em silêncio, não vê a página)
var
  PaginaModo: TInputOptionWizardPage;

function ArqModo: String;
begin
  Result := ExpandConstant('{localappdata}\ClaraMidias\modo.txt');
end;

function JaTemDados: Boolean;
var D: String;
begin
  D := ExpandConstant('{localappdata}\ClaraMidias\');
  Result := FileExists(ArqModo) or FileExists(D + 'youtube.dat') or FileExists(D + 'meta.dat') or FileExists(D + 'youtube.json');
end;

procedure InitializeWizard;
begin
  PaginaModo := CreateInputOptionPage(wpSelectTasks,
    'Como este computador vai usar o Clara Mídias?', 'Dá para trocar depois, dentro do programa.',
    'Escolha uma opção e clique em Avançar.', True, False);
  PaginaModo.Add('Master — o computador da Pascom ligado às redes (YouTube, Facebook e Instagram): coleta, publica e agenda, e manda os números para a nuvem da paróquia. Só um por paróquia.');
  PaginaModo.Add('Cliente — para o pessoal da Pascom: não se liga a nenhuma rede; lê os números do Master pela nuvem (conta Google da paróquia). Tem Painel, Inteligência, Relatórios, Assistente de post e Lives.');
  PaginaModo.SelectedValueIndex := 1;
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := (PageID = PaginaModo.ID) and JaTemDados;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var M: String;
begin
  if (CurStep = ssPostInstall) and not JaTemDados and not WizardSilent then
  begin
    if PaginaModo.SelectedValueIndex = 0 then M := 'master' else M := 'cliente';
    ForceDirectories(ExpandConstant('{localappdata}\ClaraMidias'));
    SaveStringToFile(ArqModo, M, False);
  end;
end;