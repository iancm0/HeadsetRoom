# HeadsetRoom: arquitetura

Um processo só (WinForms, .NET 10): ícone de bateria na bandeja + popups de vidro + volume (sincronia Game/Voice e teclas) + painel do fone.
Código em `src\HeadsetRoom\`. Para compilar: `build.ps1` (gera `dist\`).

## Pastas
| Pasta | O que tem |
|---|---|
| `Nucleo\` | `Contratos.cs` (`IFone`, `IModeloFone`, `IModulo`), `ContextoApp.cs` (o que os módulos recebem), `Registro.cs` (lista de fones e de módulos), `Aplicativo.cs` (bandeja, menu, detecção do fone, ciclo de vida), `Ajustes.cs`, `LogApp.cs`, `InicioComWindows.cs` |
| `Modulos\` | `ModuloBateria` (ícone, filtro de leitura falsa, aviso, reaplicar ajustes), `ModuloPopups` (mix Voz/Jogo), `ModuloVolume` (volume + teclas) |
| `Interface\` | `PainelUi.cs` (casca da janela de vidro e controles), `VidroOsd.cs` (popups + `AvisoBateria`), `IconeBateria.cs`, `IconeApp.cs` |
| `Audio\` | `VolumeUnico` (sincroniza as saídas Game e Voice do Windows), `TeclasVolume` (teclas de volume) |
| `Modelos\A50Gen4\` | `DriverA50Gen4.cs` (HID, `DonoA50`), `ModeloA50Gen4.cs` (liga o driver ao `IFone`), `PainelA50Gen4.cs` (tela) |

## Como as peças se encaixam
```
Program.cs (DPI, mutex Local\HeadsetRoom)
  -> Aplicativo.Executar
       bandeja + menu
       Registro.Modelos()  -> detecta o fone (a cada 5 s, em thread de fundo)  -> ctx.Fone (IFone, ou null)
       Registro.Modulos()  -> cada IModulo.Iniciar(ctx) na thread da interface
Módulos -> só falam com o fone por ctx.Fone; mexem na tela por ctx.NaTela(...) / ctx.DefinirIconeBandeja(...)
```
**Regra de ouro:** nenhuma parte do programa abre a base USB. Tudo passa por `ctx.Fone`. No A50 Gen 4, o `DonoA50` faz UM pedido por vez (fila interna); dois leitores ao mesmo tempo corrompem as respostas (era a causa da "bateria 2% falsa"). Isso vale também entre programas: não rode o HeadsetRoom junto com outro programa que use a mesma base.

Leituras do fone **bloqueiam até ~1 s**: sempre em thread de fundo, nunca na thread da interface. Cadência atual: mix ~2 vezes por segundo (`ModuloPopups`), bateria a cada 60 s (`ModuloBateria`). Não aumentar.

`VolumeUnico` e `TeclasVolume` usam só o Core Audio do Windows (não usam HID).
O gancho de teclado do `TeclasVolume` vive numa thread própria (laço de mensagens só dele), para o Windows não removê-lo por demora (LowLevelHooksTimeout). Diagnóstico no log (`teclas: ...`, `popup: ...`): gancho instalado/falhou (com erro Win32), saída padrão e se o filtro casou, cada tecla (tomada / não A50 / injetada), atraso do gancho. Se a captura de tela do popup falhar, o popup usa o último fundo (ou liso) e registra a pilha completa. Teste: `--aceitar-teclas-injetadas` (aceita teclas de SendInput).

## Arquivos do usuário
- Ajustes: `%APPDATA%\HeadsetRoom\ajustes.json` (`--config caminho` troca). Escala 0-100%, `null` = "não mexer". Criado com padrões neutros na primeira execução. Se ficar ilegível, o programa usa os padrões e **não** sobrescreve o arquivo.
- Log: `%LOCALAPPDATA%\HeadsetRoom\headsetroom.log` (`--log caminho` troca). Máximo ~1 MB (vira `.antigo`), linhas repetidas agrupadas.
- Opções de teste: `--demo` (driver simula o fone, não abre o USB), `--abrir-painel`, `--sair-em N`, `--teste-icone`.

### `ajustes.json`
| Chave | Valores |
|---|---|
| `fone.sidetone`, `fone.microfone` | 0-100 ou `null` |
| `fone.filtro_ruido` | 0 Streaming, 1 Noturno, 2 Casa, 3 Torneio, ou `null` |
| `fone.eq_preset` | 1..3 ou `null` |
| `bateria.avisos` | níveis de aviso, ex. `[50, 20, 10]` |
| `popups.mix`, `popups.volume`, `popups.bateria` | liga/desliga cada popup |
| `popups.mix_invertido` | `true` inverte o lado Voz/Jogo do popup do mix |
| `volume.sincronizar_game_voice`, `volume.sincronizar_mudo`, `volume.tomar_teclas`, `volume.aceitar_teclas_injetadas` (padrão true: teclados que mandam as teclas pelo app do fabricante, como o G HUB, chegam como "injetadas") | os de volume só são lidos ao iniciar |

## Escala do mix
Driver (`IFone.LerMix`): 0 = tudo Voz ... 255 = tudo Jogo. `VidroOsd.Mostrar(pos)`: pos 0 = tudo Jogo, 1 = tudo Voz. Conta: `pos = 1 - mix / 255.0` (em `ModuloPopups.MostrarMix`). Conferir no fone real; se vier trocado, `popups.mix_invertido`.

## Como adicionar OUTRO fone
1. **Driver**: uma classe (como `DonoA50`) que fala com o USB do modelo, com UM pedido por vez (fila), e de preferência um modo demonstração. Pasta nova: `Modelos\<Modelo>\`.
2. **Modelo**: duas classes (como `ModeloA50Gen4.cs`):
   - `ModeloXxx : IModeloFone` (nome, VID/PID informativos, `Criar(ctx)`);
   - `FoneXxx : IFone`: `Conectar`, `Conectado`, `LerBateria` (0..100 ou -1), `LerMix` (0..255 ou -1 se o modelo não tiver), `LerStatus`, `AplicarAjuste(chave, valor)` (escala 0-100; devolva `false` para chaves que o modelo não tem), `Liberar`, `ConexaoMudou`.
3. **Tela** (opcional): uma janela herdando de `PainelJanela` (`Interface\PainelUi.cs`), aberta por `IFone.AbrirPainel()`. Sem tela: `TemPainel => false`.
4. **Uma linha** em `Registro.Modelos()`: `l.Add(new ModeloXxx());`. O programa percorre a lista na ordem e fica com o primeiro que conectar.
5. Os módulos (bateria, popups, volume) funcionam sem mudança, desde que o `IFone` responda. Se o fone tiver ajustes que o `ajustes.json` ainda não conhece, acrescente a chave em `Ajustes.cs` e em `ModuloBateria.ReaplicarAjustes`.

## Como adicionar um módulo novo
Classe que implementa `IModulo` (`Iniciar(ctx)` na thread da interface; `Parar()` ao sair) + uma linha em `Registro.Modulos()`. Itens de menu: `ctx.AdicionarMenu("Texto", acao)`. Log: `ctx.Log("...")`. Ajustes: `ctx.Ajustes`.

## Pendências conhecidas
- Fonte Inter: só há fonte **variável** instalada; nada embutido (o código cai para Segoe UI se a Inter não existir). Se um dia embutir arquivos estáticos, incluir a licença OFL.
- Créditos: A50 Control (demoriaan, MIT) e a biblioteca backdrop (Kyant0, inspiração) estão citados nos comentários e no "Sobre"; o texto da licença MIT do A50 Control está em `THIRD-PARTY-NOTICES.md`.
