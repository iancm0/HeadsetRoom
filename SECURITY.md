# Política de segurança

**English summary:** Only the latest release is supported. Report vulnerabilities privately through the repository's Security tab ("Report a vulnerability"), never in a public issue. Include what, where, how to reproduce and the impact. Response is best effort, since this is a one-person project. Scope: the app and the commands it sends to the headset.

## Versões suportadas

Só a **última release** recebe correções. Se você achou algo numa versão antiga, atualize e teste de novo antes de relatar.

## Como relatar uma vulnerabilidade

**Não abra issue pública** para falhas de segurança.

Use o relato privado do GitHub: vá na aba **Security** do repositório e clique em **Report a vulnerability** (ou abra https://github.com/iancm0/HeadsetRoom/security/advisories/new). Só os mantenedores veem o relato.

Inclua, se puder:

- o que é a falha e qual o impacto (o que alguém conseguiria fazer);
- a versão do HeadsetRoom e a do Windows;
- o modelo do fone, se for relevante;
- os passos para reproduzir;
- uma sugestão de correção, se tiver.

Não coloque no relato dados pessoais seus (caminhos com nome de usuário, e-mails, tokens).

## Prazo de resposta

É um projeto mantido por **uma pessoa**, então o prazo é de **melhor esforço**: vou tentar confirmar o recebimento e dar um retorno assim que possível, sem prazo garantido. Correções saem em uma nova release e o crédito é dado a quem relatou, se a pessoa quiser.

## Escopo

Está no escopo:

- o aplicativo HeadsetRoom (executáveis gerados pelo `build.ps1` e o código deste repositório);
- os comandos que o app envia ao fone e à base USB, incluindo qualquer comando que possa travar ou danificar o aparelho;
- os arquivos que o app lê e grava (`ajustes.json`, log).

Fora do escopo: falhas no Windows, nos drivers, no firmware ou nos aplicativos oficiais do fabricante, e em projetos de terceiros citados em [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) (relate a eles diretamente).
