<p align="center">
  <img src="assets/icone/headsetroom-256.png" alt="Ícone do HeadsetRoom" width="128">
</p>

# HeadsetRoom

Aplicativo de bandeja para Windows que controla fones sem precisar do software oficial. Compatível com o **Astro A50 Gen 4** (base USB `9886:002C`, no modo PC).

> 🧩 **App feito em low-code.** O autor definiu o que o app devia fazer, decidiu o visual e testou tudo no uso real; o código foi escrito com ajuda de IA (Claude Code). Veja [Como foi feito](#como-foi-feito).

> **Projeto não oficial, sem vínculo com a Logitech ou a ASTRO Gaming.**
> "Astro", "A50" e "Logitech" são marcas de seus respectivos donos, citadas apenas para indicar compatibilidade.
> Use por sua conta e risco. O app só envia comandos conhecidos e mapeados, e **nunca atualiza o firmware** do fone.

## Prints

| | |
|---|---|
| ![Painel: equalizador](assets/prints/painel-equalizador.png) | ![Painel: microfone](assets/prints/painel-microfone.png) |
| ![Popup do mix Voz/Jogo](assets/prints/popup-mix.png) | ![Popup de volume](assets/prints/popup-volume.png) |
| ![Popup de bateria](assets/prints/popup-bateria.png) | ![Ícone na bandeja](assets/prints/bandeja.png) |

## O que faz

- **Ícone de bateria na bandeja**: uma bateria em pé que esvazia conforme a carga. Cores: verde acima de 50%, laranja de 21% a 50%, vermelho até 20%, azul carregando e cinza quando o fone está desligado ou ainda não foi lido. O % aparece ao passar o mouse.
  - **Filtro contra leituras falsas**: leituras suspeitas (falha, "desligado" de repente, queda de mais de 15 pontos ou um nível que dispararia aviso) só são aceitas depois de uma segunda leitura confirmar, 5 segundos depois.
  - **Aviso de bateria baixa** em popup de vidro, por padrão em 50%, 20% e 10% (configurável).
- **Popups de vidro** (refração, dispersão e aro de luz, desenhados do zero em GDI+):
  - **mix Voz/Jogo** ao girar a rodinha do mix do fone;
  - **volume do Windows**, com indicação de mudo;
  - **bateria** (os avisos acima).
- **Volume único**: sincroniza as saídas "Astro A50 Game" e "Astro A50 Voice" do Windows (nível e mudo, nos dois sentidos). Quando o fone é a saída de áudio padrão, as teclas de volume do teclado mostram só o popup do app (em vez do aviso do Windows).
- **Painel** (duplo clique no ícone):
  - **Equalizador** de 5 bandas com gráfico, 3 presets do fone, presets de fábrica e importar/exportar de presets (`.ini`);
  - **Microfone**: volume, retorno da sua voz (sidetone), filtro de ruído e som do microfone;
  - **Mix**: equilíbrio Voz/Jogo ao ligar o fone, leitura do mix ao vivo e volumes da saída de transmissão (stream);
  - **Base**: brilho da luz, desligamento automático e volume dos avisos sonoros do fone;
  - **Sobre**: bateria, estado da base e versões de firmware (somente leitura).
- **Reaplica seus ajustes** (`ajustes.json`) quando o fone conecta ou reconecta.
- **Iniciar com o Windows**: opção no menu do ícone.

## Por que existe

O software oficial (ASTRO Command Center) costumava ficar "offline" sozinho. O HeadsetRoom é **um processo só** que fala com a base: isso evita que dois leitores peçam dados ao mesmo tempo e corrompam as respostas (a causa de leituras de bateria falsas, como "2%").

## Instalação

Não há instalador. Baixe da página de **Releases** do GitHub, coloque o `.exe` numa pasta e execute. Duas versões:

| Versão | Tamanho | Requisito |
|---|---|---|
| `HeadsetRoom.exe` | pequena | [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) instalado |
| `HeadsetRoom-autonomo\HeadsetRoom.exe` | maior | nada para instalar |

**Importante:** feche o ASTRO Command Center e qualquer outro programa que use a base do fone. Só um programa por vez pode falar com ela.

## Uso

Clique com o botão direito no ícone da bandeja:

- linha de estado (modelo e bateria; só informativa)
- **Abrir painel** (o mesmo que clicar duas vezes no ícone)
- **Atualizar bateria**
- **Reaplicar ajustes**
- **Iniciar com o Windows** (marcado quando ativo)
- **Abrir pasta de ajustes**
- **Sobre o HeadsetRoom**
- **Sair**

Se o fone não for encontrado, o app tenta de novo sozinho a cada 5 segundos.

## Ajustes

Arquivo: `%APPDATA%\HeadsetRoom\ajustes.json`, criado com valores neutros na primeira execução. Escala sempre de 0 a 100; `null` significa "não mexer". Se o arquivo ficar ilegível, o app usa os padrões e **não** o sobrescreve, para você poder corrigir.

```jsonc
{
  "fone": {
    "sidetone": null,      // retorno da sua voz, 0-100 (0 desliga)
    "microfone": null,     // volume do microfone, 0-100
    "filtro_ruido": null,  // 0 Transmissão, 1 Noturno, 2 Casa, 3 Torneio
    "eq_preset": null      // preset do equalizador, 1 a 3
  },
  "bateria": {
    "avisos": [50, 20, 10] // níveis (%) que disparam o popup de bateria baixa
  },
  "popups": {
    "mix": true,           // popup do mix Voz/Jogo
    "volume": true,        // popup do volume do Windows
    "bateria": true,       // popup de bateria baixa
    "mix_invertido": false // true inverte o lado Voz/Jogo do popup do mix
  },
  "volume": {              // estes só são lidos ao iniciar (mudou? reinicie o app)
    "sincronizar_game_voice": true,
    "sincronizar_mudo": true,
    "tomar_teclas": true,
    "aceitar_teclas_injetadas": true // teclas de volume enviadas por software (ex.: G HUB)
  }
}
```

(O arquivo real não deve ter comentários, embora o leitor os aceite.)

Log: `%LOCALAPPDATA%\HeadsetRoom\headsetroom.log` (até cerca de 1 MB; depois vira `.antigo`).

## Limitações conhecidas

- A **roda de volume do fone** e o **mudo da haste do microfone** não enviam sinal ao PC, então não há como mostrar popup para eles. Por isso o Windows manda no volume e a roda do fone fica no máximo.
- Os ajustes enviados pelo app **não ficam gravados na base** (o painel tem a opção de gravar); por isso o app os reaplica ao conectar.
- O **bipe do centro do ChatMix** é um som do próprio fone: não segue o volume do Windows e não desliga com o "Volume dos avisos".
- Muitos teclados enviam as teclas de volume "por software" (ex.: pelo G HUB). O app aceita essas teclas por padrão (`"aceitar_teclas_injetadas": true` em `volume`); se algum programa seu precisar que elas passem direto para o Windows, mude para `false` e reinicie o app.
- Testado **apenas no Windows 11** e com o **Astro A50 Gen 4**.

## Compilar

Requer o [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Gera em `dist\`: `HeadsetRoom.exe` (depende do runtime) e `HeadsetRoom-autonomo\HeadsetRoom.exe` (autônomo, win-x64).

Opções de linha de comando (úteis para testar):

| Opção | O que faz |
|---|---|
| `--demo` | o driver simula o fone, sem abrir o USB |
| `--abrir-painel` | abre o painel assim que o fone for encontrado |
| `--sair-em N` | fecha sozinho depois de N segundos |
| `--config caminho` | usa outro `ajustes.json` |
| `--log caminho` | usa outro arquivo de log |
| `--teste-icone` | liga o módulo de teste de leituras do ícone |
| `--simular-aviso-bateria N` | mostra o popup de bateria com N%, após 3 s (não lê nem grava nada no fone) |

## Arquitetura e como adicionar outro fone

Um processo só (WinForms, .NET 10) com três módulos (bateria, popups, volume) que conversam com o fone apenas pela interface `IFone`. Cada modelo de fone é um driver + uma classe de modelo, registrados em uma linha em `Registro.Modelos()`. Detalhes, regras (uma só dona da base USB) e passo a passo em [docs/ARQUITETURA.md](docs/ARQUITETURA.md).


## Como foi feito

O HeadsetRoom é um projeto **low-code**: quem fez não escreveu o código à mão. O trabalho foi descrever o problema, pesquisar o comportamento do fone, escolher o visual (vidro, cores Voz/Jogo, fonte Inter) e testar cada parte com o fone de verdade. O código em C# foi gerado e revisado com ajuda de IA (Claude Code, da Anthropic), com uma regra fixa: nada vai para o fone sem estar mapeado e explicado.

## Como contribuir

Contribuições são bem-vindas! Leia o [CONTRIBUTING.md](CONTRIBUTING.md), o [Código de Conduta](CODE_OF_CONDUCT.md) e, para falhas de segurança, o [SECURITY.md](SECURITY.md).
Regra principal: **nunca mande ao fone comandos HID não documentados ou adivinhados**; todo comando novo precisa de uma fonte citada no PR.

## Créditos

Veja [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Em especial, o protocolo da base e o gráfico do equalizador vêm do [A50 Control](https://github.com/demoriaan/astro-a50-control) (MIT).

## Licença

[MIT](LICENSE). Copyright (c) 2026 HeadsetRoom contributors.
