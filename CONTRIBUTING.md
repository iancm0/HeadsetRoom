# Como contribuir com o HeadsetRoom

**English summary:** Contributions are welcome. Open an issue first (bug, feature request or "new headset support" form), then fork, branch and open a pull request against `main`. Every outside change needs the maintainer's approval and must compile in CI. There are no automated tests, so test by hand with the headset. Hard rule: never send undocumented or guessed HID commands to a headset; every new command needs a cited source. Contributions are licensed under MIT.

Obrigado por querer ajudar! O HeadsetRoom é um projeto **não oficial**, mantido por uma pessoa ([@iancm0](https://github.com/iancm0)). Leia este guia antes de abrir uma issue ou um pull request.

Ao participar, você concorda em seguir o [Código de Conduta](CODE_OF_CONDUCT.md).

## Como reportar bug, pedir recurso ou pedir fone novo

Use os formulários em [Issues](https://github.com/iancm0/HeadsetRoom/issues/new/choose):

- **Bug**: algo não funciona como deveria.
- **Pedido de recurso**: uma ideia de melhoria.
- **Suporte a fone novo**: você quer o seu fone no app. Informe marca, modelo e o VID:PID.

Antes de abrir, procure se já existe uma issue parecida. Para dúvidas e conversa, use as [Discussions](https://github.com/iancm0/HeadsetRoom/discussions). Falha de segurança **não** vai em issue pública: veja [SECURITY.md](SECURITY.md).

## Fluxo de contribuição

1. Faça um **fork** do repositório.
2. Crie uma **branch** a partir da `main` (ex.: `corrige-popup-bateria`).
3. Faça a mudança, compile e teste (veja abaixo).
4. Abra um **pull request para `main`**, preenchendo o modelo que aparece.

Regras do repositório:

- Toda mudança de fora precisa da **aprovação do mantenedor** antes de entrar.
- O CI (GitHub Actions, workflow "Compilar") compila o PR. Se falhar, o PR não entra.
- Prefira PRs pequenos e com um assunto só. Mudanças grandes: abra uma issue antes para combinar.

## Como compilar

Pré-requisito: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) no Windows.

Compilação completa (gera os executáveis em `dist\`):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

Para uma checagem rápida, basta:

```powershell
dotnet build src\HeadsetRoom\HeadsetRoom.csproj -c Release
```

## Como testar

**Não há testes automáticos.** O teste é feito à mão, com o fone conectado. Rode o app e confira o que a sua mudança pode ter afetado:

- **Bateria**: o ícone na bandeja mostra a porcentagem certa e muda de cor/estado ao carregar ou desligar o fone.
- **Popups**: o popup do mix Voz/Jogo, o do volume e o aviso de bateria aparecem e somem sem travar.
- **Volume**: as saídas Game e Voice do Windows andam juntas; as teclas de volume funcionam.
- **Painel**: abre, mostra os valores do fone e aplica os ajustes.
- **Encerrar e reabrir**: o app sai sem deixar processo preso e reaplica os ajustes ao reconectar.

Sem o fone por perto, dá para olhar a interface com `--demo` (o driver simula o fone e não abre o USB). Outras opções de teste estão no [README](README.md#compilar).

**Log do app:** fica em `%LOCALAPPDATA%\HeadsetRoom\headsetroom.log` (ou no caminho dado em `--log`). Olhe ali quando algo falhar; ele ajuda muito nos relatos de bug. Antes de colar trechos numa issue ou PR, apague dados pessoais (veja "Privacidade").

## Estilo de código

Siga o que já existe no projeto:

- C# com **chaves em linha própria**, **4 espaços** de indentação (sem tabs).
- Nomes de classes, métodos e variáveis **em português** (ex.: `LerBateria`, `ModuloPopups`, `ContextoApp`). Interfaces começam com `I` (`IFone`).
- Comentários em português, curtos, explicando o **porquê**.
- Projeto com `ImplicitUsings` **desligado**: escreva os `using` de cada arquivo.
- `Nullable` **desligado**: não use `?` de referência nula nem `!`.
- Estilo simples, próximo de C# 5 (sem dependências externas); siga o que o arquivo ao redor já faz.
- Leituras do fone **bloqueiam até ~1 s**: faça em thread de fundo, nunca na thread da interface.
- Arquivos de código usam CRLF e os `.md` usam LF (veja `.gitattributes`); o Git cuida disso, não force outra coisa.

## Como adicionar suporte a um fone novo

Resumo; o detalhe está em [docs/ARQUITETURA.md](docs/ARQUITETURA.md). Use a pasta `src\HeadsetRoom\Modelos\A50Gen4\` como exemplo.

1. **Driver**: crie `src\HeadsetRoom\Modelos\<Modelo>\Driver<Modelo>.cs`, uma classe que fala com o USB do modelo (como `DonoA50` em `DriverA50Gen4.cs`). Um pedido por vez (fila interna) e, de preferência, um modo demonstração.
2. **Modelo**: crie `Modelo<Modelo>.cs` com duas classes: `ModeloXxx : IModeloFone` (nome, VID/PID, `Criar(ctx)`) e `FoneXxx : IFone` (bateria, mix, status, ajustes etc.). As interfaces estão em `src\HeadsetRoom\Nucleo\Contratos.cs`.
3. **Tela por modelo** (opcional): `Painel<Modelo>.cs`, uma janela herdando de `PainelJanela` (`Interface\PainelUi.cs`). Sem tela, use `TemPainel => false`.
4. **Registro**: acrescente uma linha em `Registro.Modelos()` (`l.Add(new ModeloXxx());`).
5. Os módulos (bateria, popups, volume) funcionam sem mudança se o `IFone` responder. Se o fone tiver ajustes novos, acrescente a chave em `Ajustes.cs` e em `ModuloBateria.ReaplicarAjustes`.

Regra de ouro: **nenhuma outra parte do programa abre a base USB**; tudo passa por `ctx.Fone`.

## Regra de segurança do hardware (leia com atenção)

> **Nunca mande ao fone um comando HID não documentado ou adivinhado.**
> Comandos inventados, testados "para ver o que acontece" ou obtidos por varredura de comandos podem travar ou estragar o fone ou a base, e isso pode não ter volta.

- **Todo comando novo precisa de uma fonte**, citada no PR: documentação pública do fabricante, projeto open source (como o [HeadsetControl](https://github.com/Sapd/HeadsetControl) ou o [A50 Control](https://github.com/demoriaan/astro-a50-control)) ou captura do app oficial do fabricante.
- **Nada de firmware**: nada de atualização, DFU, reset de fábrica ou escrita em regiões internas do fone.
- Comandos que gravam na base (memória do aparelho) só rodam quando o usuário pede, nunca sozinhos nem em laço.
- PRs que mandem comandos sem fonte clara serão recusados.

## Privacidade

Em issues e PRs, **não coloque**: caminhos com seu nome de usuário (ex.: `C:\Users\seunome\...`), e-mails, tokens, nem logs com dados pessoais. Revise prints e trechos de log antes de enviar e troque o que for pessoal por algo genérico (ex.: `C:\Users\<usuario>\...`).

## Licença

O projeto é [MIT](LICENSE). Ao enviar uma contribuição, você concorda que ela entra sob a mesma licença MIT.

Se você usar **código de terceiros**, ele precisa ter licença compatível com a MIT, e você deve incluir o aviso e o texto da licença em [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) no mesmo PR. Não copie código sem licença clara.
