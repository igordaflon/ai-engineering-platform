# AI Engineering Platform

Plataforma de orquestração de agentes especializados em engenharia de software. Uma demanda vira primeiro uma **spec**, que é esclarecida, revisada e assinada por pessoas. Só depois uma squad de agentes a implementa, testa, revisa e abre um pull request.

Nada é desenvolvido só porque um card mudou de coluna:

1. A PO ou o Tech Lead descrevem a necessidade num card do Jira, com os critérios de aceite, e o movem para **"Gerar spec"**.
2. Um agente escreve a spec a partir do card e do repositório, que ele só lê. As dúvidas viram perguntas.
3. A PO ou o Tech Lead respondem no painel. O agente de **clarify** incorpora as respostas.
4. O **quality** revisa a spec: primeiro regras automáticas, depois um agente. Se barrar, a spec volta ao clarify, em loop, até passar ou atingir o limite de rodadas.
5. A spec recebe as **assinaturas** exigidas pela criticidade, no painel, com login pelo Microsoft Entra ID.
6. Um **Tech Lead que assinou** aciona **Iniciar**. A squad desenvolve a partir da revisão assinada, e não do card, e abre o PR.

| Criticidade | Assinaturas exigidas |
|---|---|
| Baixa | Tech Lead |
| Média | Tech Lead e Arquitetura |
| Alta | Tech Lead, Arquitetura e Segurança |

Cada papel precisa de uma pessoa diferente. Cada assinatura vale para uma revisão, identificada pelo hash SHA-256 do conteúdo: qualquer edição invalida todas.

Os agentes seguem a **constitution** do repositório alvo e o **perfil de stack** da plataforma, e não são de uma stack específica. Há dois provedores de IA:

- **Demo** (padrão): respostas simuladas, sem chamadas a modelos, chaves ou custos.
- **Anthropic**: Claude pela API da Anthropic, com o SDK oficial.

## Como executar

Pré-requisitos:

- [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) (10.0.300 ou superior).
- `git` no PATH.
- As ferramentas de build da stack do repositório alvo, porque a squad compila e testa na máquina.

São dois programas:

| Programa | Para quê |
|---|---|
| **Painel web** (`AIEngineeringPlatform.Web`) | O uso real: login, specs, perguntas, assinaturas, início do desenvolvimento, visão geral. Roda também a automação pelo Jira |
| **CLI** (`AIEngineeringPlatform.Cli`) | Consultar o histórico e demonstrar o workflow em modo de simulação. Não gera spec, não abre PR e não mexe no Jira |

```
dotnet build
dotnet run --project src/AIEngineeringPlatform.Web
```

No ambiente Development, o painel abre em https://localhost:7080 com **usuários fictícios** (PO, dois Tech Leads, Arquitetura, Segurança e alguém com dois papéis). Esse modo só funciona nesta máquina: o painel se recusa a escutar na rede e rejeita conexões de fora. Em qualquer outro ambiente, o login é pelo Entra ID: veja [docs/entra-id.md](docs/entra-id.md).

O banco SQLite é criado na primeira execução e é compartilhado pelos dois programas.

> **Atenção:** o painel lê os mesmos User Secrets da CLI. Se eles tiverem o token do Jira e `Automation:Repositories`, a automação consulta e move cards de verdade assim que o painel sobe. Para só olhar o painel, desligue a automação: `$env:Web__EnableAutomation = "false"`.

## O fluxo de uma demanda

| Momento | Card no Jira | Painel |
|---|---|---|
| Card entra em "Gerar spec" | Vai para "Em especificação" e recebe um comentário | A spec aparece em "Com os agentes" |
| O agente tem perguntas | Comentário pedindo que a PO ou o Tech Lead respondam no painel | Aba **Perguntas**: responder e enviar ao clarify |
| O quality barra a spec | Continua em "Em especificação" | Aba **Quality**: os apontamentos de cada rodada |
| O quality barra no limite de rodadas | Comentário pedindo uma pessoa | "Precisa de atenção": editar a spec, fazer uma pergunta ou pedir nova revisão ao agente |
| O quality aprova | Vai para "Aguardando aprovação", com os papéis que assinam | Aba **Assinaturas** |
| Uma assinatura rejeita | Volta para "Em especificação". As assinaturas caem | O motivo vai para o clarify |
| Todas as assinaturas foram dadas | Vai para "Aprovada" | **Iniciar desenvolvimento**, só para um Tech Lead que assinou |
| Tech Lead inicia | Vai para "Em desenvolvimento" | "Agora", na visão geral, etapa por etapa |
| PR aberto | Vai para "Aguardando validação", com o link e o consumo | Histórico e indicadores |
| Falha, ou nenhuma alteração | Vai para "Falha na IA", com o erro e o consumo | **Tentar o desenvolvimento de novo**, para o Tech Lead que assinou |

A fila do desenvolvimento fica no banco, e não no Jira: mover o card para "Em desenvolvimento" à mão não inicia nada. O desenvolvimento roda uma spec por vez.

**Para ligar a automação:**

1. No quadro, crie os status "Gerar spec", "Em especificação", "Aguardando aprovação", "Aprovada", "Em desenvolvimento", "Aguardando validação" e "Falha na IA", ou ajuste os nomes em `Automation:*` e `Jira:ReviewStatus`. O fluxo do quadro precisa permitir as transições entre eles.
2. Configure o repositório de cada projeto do Jira e as credenciais (veja [Jira e GitHub](#jira-e-github)):

   ```
   dotnet user-secrets set "Automation:Repositories:KAN" "https://github.com/<dono>/<repo>.git" --project src/AIEngineeringPlatform.Web
   ```

3. Configure `Automation:DashboardUrl` com o endereço do painel, para os comentários do card trazerem o link da spec.
4. Execute o painel. O terminal mostra o andamento da esteira da spec e do desenvolvimento.

## O painel

| Tela | O que tem |
|---|---|
| **Visão geral** (`/`) | Execução em andamento etapa por etapa, fila, atividade, indicadores (PRs abertos, taxa de conclusão, aprovação na primeira revisão, tempo e custo por card), gráficos e histórico. Atualiza a cada 4 segundos |
| **Specs** (`/specs`) | As specs por situação: com as pessoas, com os agentes, em desenvolvimento, descartadas. Mostra quantas aguardam você |
| **Spec** (`/specs/{id}`) | O próximo passo e as ações dele, e as abas Spec, Perguntas, Quality, Assinaturas, Revisões (com diff), Auditoria e Card original |

Quem pode fazer o quê:

| Ação | Quem |
|---|---|
| Responder e enviar perguntas, fazer perguntas, editar a spec, pedir nova revisão ao agente, tentar de novo uma etapa de agente | PO ou Tech Lead |
| Mudar a criticidade | Qualquer papel. Rebaixar exige o papel mais alto que deixaria de assinar |
| Assinar ou rejeitar | O papel exigido pela criticidade, com comentário obrigatório |
| Iniciar o desenvolvimento e tentar de novo depois de uma falha | Só o Tech Lead que assinou a revisão aprovada |
| Descartar a spec | Tech Lead |

**Proteções:**

- Assinar, rejeitar, iniciar, descartar e rebaixar a criticidade exigem login recente (10 minutos por padrão). O painel oferece "Confirmar identidade", que pede a senha de novo e volta para a mesma aba.
- Cada ação confere se a spec ainda está na versão que estava na tela. Se um agente ou outra pessoa a alterou nesse meio tempo, a ação é recusada.
- Antes de iniciar, a plataforma confere se o conteúdo gravado ainda corresponde ao hash assinado.
- A auditoria só cresce: o banco recusa alterar ou apagar um evento, uma revisão ou uma assinatura. Uma assinatura só pode ser invalidada, nunca removida.

A visão geral pode ficar aberta sem login numa TV, com `Web:AllowAnonymousOverview`. Ela mostra títulos de demandas e erros, então use só numa rede confiável. As specs continuam exigindo login.

## A CLI

A CLI só executa em modo de simulação. Execuções reais começam pelo painel.

```
dotnet run --project src/AIEngineeringPlatform.Cli
```

Sem argumentos, ela abre um menu. Os mesmos comandos existem diretamente:

| Comando | O que faz |
|---|---|
| `new "<demanda>" [--repo <pasta ou URL>]` | Demonstra o workflow de desenvolvimento com o DemoProvider. Com `--repo`, a squad trabalha numa cópia local do repositório e faz commit numa branch `squad/...`. Nada é enviado: sem PR e sem card |
| `history` | Lista as 20 execuções mais recentes, inclusive as do painel |
| `show <nº ou id>` | Mostra o resultado de cada etapa |
| `show <nº ou id> --json` | Mostra o conteúdo exato que cada agente recebeu e produziu |

Se algum agente estiver configurado com um provedor real, o `new` se recusa a executar. O código de saída é 0 em caso de sucesso, 1 em caso de falha ou cancelamento e 2 para uso incorreto.

> **Atenção:** a squad executa os comandos de build e teste do repositório alvo na máquina. Esses comandos rodam o código do repositório. Use apenas repositórios confiáveis.

## Como configurar

A configuração do painel fica em [appsettings.json](src/AIEngineeringPlatform.Web/appsettings.json), e a da CLI, em [appsettings.json](src/AIEngineeringPlatform.Cli/appsettings.json). Variáveis de ambiente têm precedência sobre o arquivo e usam `__` como separador, por exemplo `AI__Agents__QA__Model`. Os dois programas leem os mesmos User Secrets.

**Agentes e IA**

| Chave | Descrição |
|---|---|
| `AI:DefaultProvider` | Provedor dos agentes que não definem o seu: `Demo` ou `Anthropic` |
| `AI:Agents:<agente>:Provider` e `Model` | Provedor e modelo de cada agente. Sem `Model`, vale o modelo padrão do provedor |
| `AI:Anthropic:ApiKey` | Chave da API. Use User Secrets ou variável de ambiente. Vazia, o SDK usa `ANTHROPIC_API_KEY` ou o login do `ant auth login` |
| `AI:Anthropic:DefaultModel` | Modelo padrão do Claude (`claude-haiku-5-5`, o mais barato). Para mais qualidade, use `claude-opus-5-5` |
| `AI:Anthropic:MaxOutputTokens` | Limite de tokens por resposta |
| `AI:Anthropic:Pricing:<modelo>` | Preços em US$ por milhão de tokens, usados para estimar o custo de cada etapa. Modelo fora da tabela fica sem custo. Confira em [pricing](https://platform.claude.com/docs/en/about-claude/pricing) |
| `AI:Anthropic:RefusalFallbackModel` | Modelo que atende a chamada se o principal recusar por classificador de segurança. Vazio desativa |
| `AI:Demo:ResponseDelayMilliseconds` | Pausa por resposta simulada, para o progresso ficar visível |
| `AI:Demo:FailAgent` | Agente que deve falhar, para validar o tratamento de erros |
| `AI:Demo:ForceChangesRequired` | Faz a primeira revisão pedir ajustes, para demonstrar a rodada de correção |

Os agentes da spec são `SpecWriter`, `SpecClarifier` e `SpecQuality`. Os do desenvolvimento são `Requirements` (só na CLI; no painel a spec assinada ocupa o lugar dele), `Architecture`, `Developer`, `QA` e `CodeReviewer`. Um provedor ou agente inexistente impede a inicialização.

**Spec e assinaturas**

| Chave | Descrição |
|---|---|
| `Approval:RequiredRoles:<Low, Medium ou High>` | Papéis que assinam em cada criticidade: `TechLead`, `Architecture`, `Security`. Todo nível exige `TechLead`, e um nível mais alto contém os papéis do mais baixo |
| `Approval:MaxQualityRounds` | Rodadas seguidas que o quality pode barrar antes de a spec pedir uma pessoa (3, entre 1 e 10) |

**Painel e login**

| Chave | Descrição |
|---|---|
| `Web:EnableAutomation` | Liga a esteira da spec e o desenvolvimento junto com o painel (`true`) |
| `Web:AllowAnonymousOverview` | Deixa a visão geral aberta sem login (`false`) |
| `Authentication:Mode` | `EntraId` (padrão) ou `Development` (usuários fictícios, só no ambiente Development e em localhost) |
| `Authentication:SessionHours` | Por quanto tempo o login vale sem uso (8) |
| `Authentication:RecentSignInMinutes` | Prazo do login para assinar, rejeitar, iniciar e descartar (10) |
| `AzureAd:TenantId`, `ClientId`, `Instance`, `CallbackPath` | Registro do aplicativo no Entra ID. Veja [docs/entra-id.md](docs/entra-id.md) |

O endereço do painel segue o padrão do ASP.NET Core: `ASPNETCORE_URLS` ou `--urls`.

**Jira, GitHub e automação**

| Chave | Descrição |
|---|---|
| `Jira:BaseUrl` | Endereço do Jira Cloud, como `https://empresa.atlassian.net` |
| `Jira:Email` e `Jira:ApiToken` | Credenciais do Jira. Vazias, valem as variáveis `JIRA_EMAIL` e `JIRA_API_TOKEN` |
| `Jira:ReviewStatus` | Status do card depois do PR (`Aguardando validação`). Maiúsculas e acentos não importam |
| `GitHub:Token` | Token do GitHub. Vazio, vale a variável `GITHUB_TOKEN` |
| `GitHub:Repository` | Repositório de destino do PR (`dono/nome`). Vazio, é deduzido pela URL do repositório |
| `Automation:Repositories:<projeto>` | Repositório (pasta ou URL) de cada projeto do Jira, como `"KAN": "https://github.com/dono/repo.git"`. Só os projetos listados são lidos |
| `Automation:SpecRequestStatus` | Coluna que gera a spec (`Gerar spec`) |
| `Automation:SpecInProgressStatus` | Status enquanto a spec é escrita, esclarecida e revisada (`Em especificação`) |
| `Automation:AwaitingApprovalStatus` | Status enquanto a spec aguarda assinaturas (`Aguardando aprovação`) |
| `Automation:ApprovedStatus` | Status da spec aprovada, à espera de "Iniciar" (`Aprovada`) |
| `Automation:InProgressStatus` | Status durante o desenvolvimento (`Em desenvolvimento`) |
| `Automation:FailureStatus` | Status quando o desenvolvimento falha ou termina sem alterações (`Falha na IA`) |
| `Automation:PollIntervalSeconds` | Intervalo entre consultas ao Jira (30) |
| `Automation:DashboardUrl` | Endereço do painel para os links nos comentários do card. Vazio, o comentário vai sem link |

**Squad e banco**

| Chave | Descrição |
|---|---|
| `Squad:ProfilesPath` | Pasta dos perfis de stack. Vazio usa `profiles/` ao lado do executável |
| `Squad:WorkspacesPath` | Pasta das cópias de trabalho. Vazio usa `%TEMP%\ai-squad`. As cópias não são apagadas automaticamente |
| `Squad:CommandTimeoutMinutes` | Tempo máximo de cada comando de build ou teste |
| `Squad:GitAuthorName` e `GitAuthorEmail` | Autor dos commits da squad |
| `Persistence:DatabasePath` | Caminho do banco. Vazio usa `%LOCALAPPDATA%\AIEngineeringPlatform\platform.db` |
| `Logging:LogLevel` | Nível dos logs |

### Usar o Claude

Autentique uma vez com `ant auth login` (login pelo navegador no Claude Console, sem chave para copiar) ou defina `ANTHROPIC_API_KEY`. Depois, troque o provedor, de todos os agentes ou de um por vez:

```
dotnet user-secrets set "AI:DefaultProvider" "Anthropic" --project src/AIEngineeringPlatform.Web
```

Nunca coloque a chave no `appsettings.json`.

### Jira e GitHub

**GitHub.** Crie um token fine-grained em *Settings > Developer settings > Personal access tokens*. Em *Repository access*, inclua o repositório alvo. Dê as permissões **Contents** e **Pull requests** como *Read and write*.

**Jira Cloud.** Crie um token de API em [id.atlassian.com](https://id.atlassian.com/manage-profile/security/api-tokens) (*Security > API tokens*).

Guarde as credenciais nos User Secrets:

```
dotnet user-secrets set "Jira:Email" "<seu e-mail da Atlassian>" --project src/AIEngineeringPlatform.Web
dotnet user-secrets set "Jira:ApiToken" "<token>" --project src/AIEngineeringPlatform.Web
dotnet user-secrets set "GitHub:Token" "<token>" --project src/AIEngineeringPlatform.Web
```

**O card.** A demanda é o título e a descrição do card. Os critérios de aceite são lidos da descrição: escreva um título ou uma linha "Critérios de aceite" e, abaixo dele, uma lista. Sem lista, cada parágrafo vira um critério. A spec precisa cobrir cada critério do card: o quality barra a spec que deixar um de fora.

**O pull request.** A branch se chama `squad/KAN-12-<resumo>-<id>`, e o commit inclui a spec aprovada em `specs/KAN-12.md`, com o hash e as assinaturas. O PR é aberto como **rascunho** se o parecer final da revisão for "Requer ajustes", e a descrição traz a spec, as assinaturas, os critérios de aceite para marcar, os arquivos, os testes, a verificação e os achados da revisão. Antes de a squad começar, a plataforma confere o token do GitHub, o acesso ao repositório e a transição do card para validação.

## Constitution e perfis de stack

A squad aprende o projeto por duas fontes:

| Fonte | Onde fica | Quem mantém | Conteúdo |
|---|---|---|---|
| Constitution | `.squad/constitution.md` no repositório alvo (ou `CONSTITUTION.md` na raiz) | O time do projeto | Domínio, arquitetura, convenções, proibições, definição de pronto |
| Perfil de stack | [profiles/](profiles/) nesta plataforma | A plataforma | Comandos de build e teste, idiomas da stack, checklist de revisão |

A constitution escolhe o perfil com `stack: <nome>` no cabeçalho. Sem essa linha, a stack é deduzida pelos arquivos do repositório (`*.sln`, `package.json`, `pom.xml`...). Quando as duas fontes divergem, vale a constitution.

Os comandos que a squad pode executar (`build`, `test`, `lint`, `format`) vêm do cabeçalho do perfil. A constitution pode substituí-los, um a um. Os agentes escolhem o comando pelo nome e nunca escrevem a linha de comando.

Para começar, copie [templates/constitution.md](templates/constitution.md) para `.squad/constitution.md` no repositório alvo. Para uma stack nova, crie `profiles/<stack>.md` seguindo [profiles/dotnet.md](profiles/dotnet.md).

## Como funciona

**Agentes.** São criados em C# com o `ChatClientAgent` do Microsoft Agent Framework, com as instruções em português. Os da spec ficam em [Agents/Specs](src/AIEngineeringPlatform.Agents/Specs); os do desenvolvimento, cada um na sua pasta em [AIEngineeringPlatform.Agents](src/AIEngineeringPlatform.Agents). A parte comum, que explica como usar a constitution e o perfil, fica em [AgentInstructions.cs](src/AIEngineeringPlatform.Agents/AgentInstructions.cs).

**Workflows.** A esteira da spec está em [specification.md](workflows/specification.md), e o desenvolvimento, em [feature-delivery.md](workflows/feature-delivery.md).

**Ferramentas.** Os agentes da spec só leem o repositório. Os do desenvolvimento leem, buscam, editam arquivos e executam os comandos declarados, sempre dentro de uma cópia de trabalho. Nenhum agente acessa `.git` ou altera `.squad`. Push, PR e Jira são feitos pela plataforma: nenhum agente recebe ferramenta ou credencial para isso, e nenhum agente assina ou inicia nada.

**DemoProvider.** Simula cada agente com regras fixas e é coerente com as etapas anteriores, mas não compreende o texto. Toda execução simulada é identificada na tela e no banco, sem tokens nem custo.

## Estrutura

| Caminho | Conteúdo |
|---|---|
| `src/AIEngineeringPlatform.Web` | Painel em Blazor: login, visão geral, telas de spec e o host da automação |
| `src/AIEngineeringPlatform.Cli` | Menu e comandos de consulta e simulação |
| `src/AIEngineeringPlatform.Core` | Domínio da spec, execuções, contratos dos agentes e de configuração |
| `src/AIEngineeringPlatform.Agents` | Agentes, instruções, ferramentas, workflows, esteira da spec (`Specs/`) e automação (`Automation/`) |
| `src/AIEngineeringPlatform.Infrastructure` | Provedores de IA, git, comandos, Jira, GitHub e persistência |
| `tests/AIEngineeringPlatform.Tests` | Testes automatizados (xUnit) |
| `profiles/` | Perfis de stack |
| `templates/` | Template de constitution para os repositórios alvo |
| `workflows/` | Documentação dos workflows |
| `docs/` | Configuração do Entra ID e roteiro de validação manual |

```
dotnet test --project tests/AIEngineeringPlatform.Tests
```

## Tecnologias

.NET 10, ASP.NET Core com Blazor (Interactive Server), Fluent UI Blazor, Microsoft.Identity.Web, Microsoft Agent Framework 1.29, Microsoft.Extensions.AI, SDK oficial da Anthropic, EF Core 10 com SQLite, Spectre.Console e xUnit v3. As versões ficam em [Directory.Packages.props](Directory.Packages.props).

## Mais informações

- [ARCHITECTURE.md](ARCHITECTURE.md): decisões, segurança, extensão para novos provedores e limitações conhecidas
- [docs/entra-id.md](docs/entra-id.md): registro do aplicativo, papéis e login recente
- [Validação manual](docs/validacao-manual.md): roteiro para conferir a plataforma
