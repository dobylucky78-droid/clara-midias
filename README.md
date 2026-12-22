# Clara Mídias

Programa de código aberto para **acompanhar as redes sociais da paróquia** (YouTube, Facebook e Instagram) e ver o que
tem funcionado melhor. Feito pela Pascom da Paróquia São José Operário (Ilha do Governador, RJ). É da família
[MiguelAngelus](https://github.com/dobylucky78-droid/miguelangelus).

## O que faz

- **Painel**: alcance, visualizações, interações e seguidores de cada publicação, com a curva de cada uma ao longo dos dias.
- **Inteligência**: compara dia da semana, horário, duração, tipo (vídeo, Reels, foto, carrossel, ao vivo), tempo
  litúrgico, dias de festa e os **eventos da agenda da paróquia**, e transforma isso em sugestões, só com estatística
  (sem IA).
- **Público**: idade, gênero, cidades e o horário em que os seguidores do Instagram estão online; origem do tráfego e
  aparelhos no YouTube.
- **Stories** do Instagram (lidos enquanto ainda estão no ar) e **retenção** de cada vídeo do YouTube.
- **Relatórios** em HTML (um arquivo só, com as imagens dentro) ou PDF.
- **Coleta sozinha** ao abrir e a cada 6 horas com o programa aberto.

## Baixar

O programa pronto (assinado) fica em **Releases**: baixe o **`Instalar-Clara-Midias.exe`** e instale (não pede
administrador). Quem já tem o programa recebe as versões novas sozinho: ele avisa no topo e instala por cima, sem
perder as conexões nem os números.

## Conexões

- **YouTube**: um "ID do cliente OAuth" (App para computador) do Google Cloud da paróquia, com as APIs YouTube Data e
  YouTube Analytics ativadas. Se o MiguelAngelus Cast já estiver conectado no computador, dá para reaproveitar o dele.
- **Facebook e Instagram**: um app da Meta (Login do Facebook para Empresas) ligado ao portfólio da paróquia; o
  Instagram precisa ser conta profissional ligada à Página. A chave secreta do app é colada no próprio programa.
- **Agenda**: lida da nuvem da **Secretaria MiguelAngelus** (Google Drive), usando o acesso que a Secretaria já tem
  no mesmo computador. Só título e datas dos eventos.

## Pastas

- `programa/` — o Clara Mídias (.NET 8, tela em HTML com WebView2)
  - `web/` — a tela do programa (as fotos do "Sobre" não estão no repositório)
- `marca/` — ícone
- `instalador/` — instalador (Inno Setup 6) e `gerar_versao_midias.ps1`, que publica, assina e monta a versão

## Compilar

Precisa do .NET 8 SDK. Para rodar, o computador precisa do **WebView2** (já vem no Windows 10/11).

```
cd programa
dotnet publish ClaraMidias.csproj -c Release -o ..\saida
```

## Dados e privacidade

- Só leitura: o programa não publica, não comenta e não muda nada nas contas.
- Os números ficam **só no computador** (`%LOCALAPPDATA%\ClaraMidias`); os acessos ficam cifrados pelo Windows (DPAPI).
- Nomes de pessoas (comentários e marcações) nunca vão para relatórios: eles mostram números, não pessoas.
- Nada passa por servidor nosso: o programa fala direto com o Google e com a Meta.

## Créditos

- **Miguel Aurelio Dutra Martins** — criou o MiguelAngelus
- **Marcio Aurelio Rios Martins** — idealizou e desenvolveu o Clara Mídias
- O nome é uma homenagem à **Ana Clara**, coroinha da paróquia
- Agradecimento ao **Luciano**, da Paróquia Coração Eucarístico de Jesus e Santa Marina

## Licença

MIT — veja `LICENSE`. Componentes de terceiros mantêm as suas licenças (WebView2: Microsoft).
