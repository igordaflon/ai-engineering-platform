# AI Engineering Platform

Plataforma de orquestração de agentes especializados em engenharia de software. Você informa uma demanda e cinco agentes trabalham nela em sequência: requisitos, arquitetura, implementação, qualidade e revisão.

Com `--repo`, a squad trabalha no código de verdade, numa cópia isolada do repositório e numa branch própria:

1. O Developer implementa e o QA escreve e executa os testes.
2. A plataforma roda build e testes por conta própria.
3. O revisor analisa o diff. Se pedir ajustes, há uma rodada de correção.
4. O resultado vira um commit, pronto para a revisão humana.
5. Com `--pr`, a branch vai para o GitHub e a squad abre um pull request. Com `--jira`, a demanda vem de um card do Jira, e o card vai para "Aguardando validação" depois do PR.

Com `serve`, tudo isso fica automático: a squad pega os cards da coluna "Pronto para IA", um por vez. Um painel web mostra a execução em andamento, etapa por etapa, a fila e os indicadores: PRs abertos, taxa de conclusão, aprovação na primeira revisão, tempo e custo por card.

Os agentes seguem a **constitution** do repositório alvo e o **perfil de stack** da plataforma, e não são de uma stack específica.

O MVP roda localmente, por linha de comando, com dois provedores:

- **Demo** (padrão): respostas simuladas, sem chamadas a modelos, chaves ou custos.
- **Anthropic**: Claude pela API da Anthropic, com o SDK oficial.

## Como executar

Pré-requisitos:

- [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) (10.0.300 ou superior).
- `git` no PATH, para usar `--repo`.
- As ferramentas de build da stack do repositório alvo, porque a squad compila e testa na sua máquina.

```
dotnet build
dotnet run --project src/AIEngineeringPlatform.Cli
```

O banco SQLite é criado na primeira execução.

## Como utilizar a CLI

Sem argumentos, a CLI abre o menu:

```
1. Nova funcionalidade
2. Histórico de execuções
3. Detalhes de uma execução
4. Sair
```

As mesmas ações existem como comandos diretos:

| Comando | O que faz |
|---|---|
| `new "<demanda>" [--repo <pasta ou URL>]` | Executa o workflow completo. Com `--repo`, a squad altera o código numa cópia do repositório e faz commit numa branch `squad/...` |
| `history` | Lista as 20 execuções mais recentes |
| `show <nº ou id>` | Mostra o resultado de cada etapa |
| `show <nº ou id> --json` | Mostra o conteúdo exato que cada agente recebeu e produziu |
| `new "<demanda>" --repo <pasta ou URL> --pr` | Como o `new` com repositório, e no final envia a branch e abre um pull request no GitHub |
| `new --jira <card> --repo <pasta ou URL>` | Usa o card do Jira como demanda, abre o pull request e move o card para validação. Aceita a chave (`KAN-12`) ou o link do card |
| `serve` | Automação: consome a coluna "Pronto para IA" do Jira e abre o painel web. Veja [Automação pelo quadro do Jira](#automação-pelo-quadro-do-jira) |
| `dashboard` | Abre só o painel web, sem automação. Mostra também as execuções iniciadas pela CLI, ao vivo |

Exemplo:

```
dotnet run --project src/AIEngineeringPlatform.Cli -- new "Implementar uma API para consulta de limite de crédito de um estabelecimento." --repo C:\git\api-credito
```

O repositório de origem nunca é alterado. O resumo da execução mostra a branch, a pasta da cópia de trabalho e o commit. Para ver o que a squad fez, abra essa pasta e use `git log -1 -p`.

> **Atenção:** a squad executa os comandos de build e teste do repositório alvo na sua máquina. Esses comandos rodam o código do repositório. Use apenas repositórios confiáveis.

Ctrl+C durante uma execução a encerra e registra o cancelamento. O código de saída é 0 em caso de sucesso, 1 em caso de falha ou cancelamento e 2 para uso incorreto.

## Como configurar

A configuração fica em [appsettings.json](src/AIEngineeringPlatform.Cli/appsettings.json). Variáveis de ambiente têm precedência sobre o arquivo e usam `__` como separador, por exemplo `AI__Agents__QA__Model`.

| Chave | Descrição |
|---|---|
| `AI:DefaultProvider` | Provedor dos agentes que não definem o seu: `Demo` ou `Anthropic` |
| `AI:Agents:<agente>:Provider` e `Model` | Provedor e modelo de cada agente. Sem `Model`, vale o modelo padrão do provedor |
| `AI:Anthropic:ApiKey` | Chave da API. Use User Secrets ou variável de ambiente. Vazia, o SDK usa `ANTHROPIC_API_KEY` ou o login do `ant auth login` |
| `AI:Anthropic:DefaultModel` | Modelo padrão do Claude (`claude-haiku-5-5`, o mais barato, para o MVP). Para mais qualidade, use `claude-opus-5-5` |
| `AI:Anthropic:MaxOutputTokens` | Limite de tokens por resposta |
| `AI:Anthropic:Pricing:<modelo>` | Preços em US$ por milhão de tokens (`Input`, `CacheWrite`, `CacheRead`, `Output` e, para o Haiku 5.5, a faixa `LongPrompt` acima de `LongPromptAboveTokens`), usados para estimar o custo de cada etapa. Modelo fora da tabela fica sem custo. Confira em [pricing](https://platform.claude.com/docs/en/about-claude/pricing) |
| `AI:Anthropic:RefusalFallbackModel` | Modelo que atende a chamada se o principal recusar por classificador de segurança. Vazio desativa |
| `Squad:ProfilesPath` | Pasta dos perfis de stack. Vazio usa `profiles/` ao lado do executável |
| `Squad:WorkspacesPath` | Pasta das cópias de trabalho. Vazio usa `%TEMP%\ai-squad`. As cópias não são apagadas automaticamente |
| `Squad:CommandTimeoutMinutes` | Tempo máximo de cada comando de build ou teste |
| `Squad:GitAuthorName` e `GitAuthorEmail` | Autor dos commits da squad |
| `Jira:BaseUrl` | Endereço do Jira Cloud, como `https://empresa.atlassian.net` |
| `Jira:ReviewStatus` | Status para onde o card vai depois do PR (`Aguardando validação`). Maiúsculas e acentos não importam |
| `Jira:Email` e `Jira:ApiToken` | Credenciais do Jira. Vazias, valem as variáveis `JIRA_EMAIL` e `JIRA_API_TOKEN` |
| `GitHub:Token` | Token do GitHub. Vazio, vale a variável `GITHUB_TOKEN` |
| `GitHub:Repository` | Repositório de destino do PR (`dono/nome`). Vazio, é deduzido pela URL em `--repo` ou pelo remote `origin` da pasta local |
| `Automation:Repositories:<projeto>` | Repositório (pasta ou URL) de cada projeto do Jira, como `"KAN": "https://github.com/dono/repo.git"`. Só os projetos listados são consumidos pelo `serve` |
| `Automation:ReadyStatus` | Coluna de onde a squad pega os cards (`Pronto para IA`) |
| `Automation:InProgressStatus` | Status do card enquanto a squad trabalha (`Em desenvolvimento`) |
| `Automation:FailureStatus` | Status do card quando a execução falha ou termina sem alterações (`Falha na IA`) |
| `Automation:PollIntervalSeconds` | Intervalo entre consultas ao Jira com a fila vazia (30) |
| `Automation:DashboardUrl` | Endereço do painel para os links nos comentários do card. Vazio, o comentário vai sem link |
| `Dashboard:Url` | Endereço em que o painel escuta (`http://localhost:5080`) |
| `AI:Demo:ResponseDelayMilliseconds` | Pausa por resposta simulada, para o progresso ficar visível |
| `AI:Demo:FailAgent` | Agente que deve falhar, para validar o tratamento de erros |
| `AI:Demo:ForceChangesRequired` | Faz a primeira revisão pedir ajustes, para demonstrar a rodada de correção |
| `Persistence:DatabasePath` | Caminho do banco. Vazio usa `%LOCALAPPDATA%\AIEngineeringPlatform\platform.db` |
| `Logging:LogLevel` | Nível dos logs, que são enviados para `stderr` |

Os agentes são `Requirements`, `Architecture`, `Developer`, `QA` e `CodeReviewer`. Um provedor ou agente inexistente impede a inicialização, com uma mensagem que aponta o problema.

### Usar o Claude

Autentique uma vez com `ant auth login` (login pelo navegador no Claude Console, sem chave para copiar) ou defina `ANTHROPIC_API_KEY`. Depois, troque o provedor:

```
$env:AI__DefaultProvider = "Anthropic"
dotnet run --project src/AIEngineeringPlatform.Cli -- new "<demanda>" --repo <pasta>
```

Também é possível migrar um agente por vez, com `AI:Agents:<agente>:Provider`. Nunca coloque a chave no `appsettings.json`.

### Jira e GitHub

**GitHub.** Crie um token fine-grained em *Settings > Developer settings > Personal access tokens*. Em *Repository access*, inclua o repositório alvo. Dê as permissões **Contents** e **Pull requests** como *Read and write*. Depois, defina a variável:

```
$env:GITHUB_TOKEN = "<token>"
```

**Jira Cloud.** Crie um token de API em [id.atlassian.com](https://id.atlassian.com/manage-profile/security/api-tokens) (*Security > API tokens*). Defina o e-mail da conta e o token:

```
$env:JIRA_EMAIL = "<seu e-mail da Atlassian>"
$env:JIRA_API_TOKEN = "<token>"
```

Para não repetir isso a cada sessão, use User Secrets: `dotnet user-secrets set "Jira:ApiToken" "<token>" --project src/AIEngineeringPlatform.Cli`. O mesmo vale para `Jira:Email` e `GitHub:Token`.

**O card.** A demanda é o título e a descrição do card. Os critérios de aceite são lidos da descrição: escreva um título ou uma linha "Critérios de aceite" e, abaixo dele, uma lista. Sem lista, cada parágrafo vira um critério, o que funciona para Dado/Quando/Então. Os agentes recebem os critérios, e o QA e o revisor conferem cada um.

**Execução.**

```
dotnet run --project src/AIEngineeringPlatform.Cli -- new --jira KAN-12 --repo https://github.com/<dono>/<repo>.git
```

1. Antes de a squad começar, a plataforma confere o token do GitHub, o acesso ao repositório e se o card pode ir para `Jira:ReviewStatus`. Um erro de configuração aparece em segundos, sem gastar a execução.
2. A branch se chama `squad/KAN-12-<resumo>-<id>`, e o commit, `feat(KAN-12): ...`. Se o Jira estiver integrado ao GitHub, o card mostra a branch e o PR.
3. O PR vai contra a branch de onde a cópia partiu. Ele é aberto como **rascunho** se o parecer final for "Requer ajustes". A descrição traz requisitos, critérios de aceite (para marcar na validação), arquivos, testes, verificação e achados da revisão.
4. O card vai para "Aguardando validação" e recebe um comentário com o link do PR e o consumo da execução: custo estimado, tokens (com a parte lida do cache), modelo, duração e consumo por etapa.

Se a squad não alterar nenhum arquivo, não há commit, PR nem mudança no card.

## Automação pelo quadro do Jira

Com o `serve`, o time só move o card para "Pronto para IA". A squad faz o resto:

| Momento | Card no Jira | Painel |
|---|---|---|
| Card entra em "Pronto para IA" | Aparece na fila, na ordem do quadro | Fila, com a posição de cada card |
| A squad pega o card do topo | Vai para "Em desenvolvimento" e recebe o comentário "A AI Squad começou a trabalhar neste card" | "Agora", com cada etapa concluída, em andamento ou prevista, o tempo e o custo até ali |
| PR aberto | Vai para "Aguardando validação", com o link do PR e o consumo (como no `--jira`) | Entra no histórico e nos indicadores |
| Falha, ou nenhuma alteração | Vai para "Falha na IA", com o erro, a etapa e o consumo | Histórico com o erro e a etapa |
| Plataforma encerrada no meio (Ctrl+C) | Volta para "Pronto para IA", para ser retomado | Execução cancelada |

Um card por vez. O card sai da fila antes de a squad começar, então não é pego duas vezes. Se ele não puder ir para "Em desenvolvimento" (fluxo do quadro sem essa transição), ele fica na fila. O painel mostra o motivo, e a plataforma tenta de novo em 15 minutos.

**Para ligar:**

1. No quadro, crie os status "Pronto para IA", "Em desenvolvimento" e "Falha na IA", ou ajuste os nomes em `Automation:*`. O fluxo precisa permitir as transições Pronto para IA → Em desenvolvimento → Aguardando validação ou Falha na IA, e Em desenvolvimento → Pronto para IA.
2. Configure o repositório de cada projeto. Ele fica no `appsettings.json` ou nos User Secrets:

   ```
   dotnet user-secrets set "Automation:Repositories:KAN" "https://github.com/<dono>/<repo>.git" --project src/AIEngineeringPlatform.Cli
   ```

3. Com as credenciais do Jira e do GitHub definidas (veja acima), execute:

   ```
   dotnet run --project src/AIEngineeringPlatform.Cli -- serve
   ```

4. Abra o painel em http://localhost:5080. O terminal também mostra o andamento.

**O painel** se atualiza sozinho a cada 4 segundos, então pode ficar aberto numa TV. Ele tem:
- filtro de período (7, 30 e 90 dias ou tudo) e a opção de incluir execuções simuladas;
- indicadores: PRs abertos, taxa de conclusão (concluídas sobre concluídas e com falha), aprovação na primeira revisão, tempo típico por card (mediana), custo por PR (inclui as execuções com falha) e custo total;
- gráficos de execuções por dia e de custo por agente, com a tabela dos dados;
- histórico com o detalhe de cada execução: etapas, modelo, duração, tokens, custo e parecer da revisão.

O link `?execucao=<id>` abre direto o detalhe de uma execução, e `?dias=7&simuladas=1` fixa os filtros.

Nada no painel é estimado além do custo, que vem da tabela de preços. Execuções simuladas ficam fora dos indicadores por padrão.

> **Atenção:** o painel não tem login. Por padrão, ele só aceita conexões desta máquina. Para abri-lo numa TV, use `Dashboard:Url` = `http://0.0.0.0:5080`, só numa rede confiável: ele mostra o texto das demandas e os erros.

## Constitution e perfis de stack

A squad não é de uma stack específica. Ela aprende o projeto por duas fontes:

| Fonte | Onde fica | Quem mantém | Conteúdo |
|---|---|---|---|
| Constitution | `.squad/constitution.md` no repositório alvo (ou `CONSTITUTION.md` na raiz) | O time do projeto | Domínio, arquitetura, convenções, proibições, definição de pronto |
| Perfil de stack | [profiles/](profiles/) nesta plataforma | A plataforma | Comandos de build e teste, idiomas da stack, checklist de revisão |

A constitution escolhe o perfil com `stack: <nome>` no cabeçalho. Sem essa linha, a stack é deduzida pelos arquivos do repositório (`*.sln`, `package.json`, `pom.xml`...). Quando as duas fontes divergem, vale a constitution.

Os comandos que a squad pode executar (`build`, `test`, `lint`, `format`) vêm do cabeçalho do perfil. A constitution pode substituí-los, um a um. Os agentes escolhem o comando pelo nome e nunca escrevem a linha de comando.

Para começar, copie [templates/constitution.md](templates/constitution.md) para `.squad/constitution.md` no repositório alvo. Para uma stack nova, crie `profiles/<stack>.md` seguindo [profiles/dotnet.md](profiles/dotnet.md).

## Como funciona

**Agentes.** São criados em C# com o `ChatClientAgent` do Microsoft Agent Framework. Cada um tem a sua pasta em [AIEngineeringPlatform.Agents](src/AIEngineeringPlatform.Agents), com a definição e as instruções em português. Para mudar o comportamento de um agente, edite o arquivo `*Instructions.cs` dele. A parte comum a todos, que explica como usar a constitution e o perfil, fica em [AgentInstructions.cs](src/AIEngineeringPlatform.Agents/AgentInstructions.cs).

**Workflow.** O Software Feature Delivery executa os agentes em sequência. Cada agente recebe a demanda original e os resultados de todas as etapas anteriores. Com repositório, há também a verificação de build e testes e uma rodada de correção. Os detalhes estão em [feature-delivery.md](workflows/feature-delivery.md).

**Ferramentas.** Com repositório, os agentes leem, buscam, editam arquivos e executam os comandos do projeto, sempre dentro da cópia de trabalho. Nenhum agente acessa `.git`, e nenhum altera `.squad`. Push, PR e Jira são feitos pela plataforma, e não pelos agentes: nenhum agente recebe ferramenta ou credencial para isso.

**DemoProvider.** Simula cada agente com regras fixas. Ele identifica palavras-chave na demanda e lê os resultados anteriores no contexto recebido, então as etapas são coerentes entre si. Ele não compreende o texto: demandas fora dos temas conhecidos geram respostas genéricas. Com repositório, o Developer simulado grava um documento com a proposta, usando a ferramenta real de escrita. Assim o fluxo até o commit pode ser demonstrado sem custo. Toda execução simulada é identificada na tela e no banco, e tokens e custos ficam como indisponíveis.

## Estrutura

| Caminho | Conteúdo |
|---|---|
| `src/AIEngineeringPlatform.Cli` | Menu, comandos, apresentação e o painel web (`Dashboard/`) |
| `src/AIEngineeringPlatform.Core` | Execuções, contratos dos agentes e de configuração |
| `src/AIEngineeringPlatform.Agents` | Agentes, instruções, ferramentas, workflow e a automação pelo Jira (`Automation/`) |
| `src/AIEngineeringPlatform.Infrastructure` | Provedores de IA, git, execução de comandos e persistência |
| `profiles/` | Perfis de stack |
| `templates/` | Template de constitution para os repositórios alvo |
| `workflows/` | Documentação dos workflows |
| `docs/` | Roteiro de validação manual |

## Tecnologias

.NET 10, Microsoft Agent Framework 1.29, Microsoft.Extensions.AI, SDK oficial da Anthropic, EF Core 10 com SQLite, Spectre.Console e ASP.NET Core (painel). As versões ficam em [Directory.Packages.props](Directory.Packages.props).

## Mais informações

- [ARCHITECTURE.md](ARCHITECTURE.md): decisões, extensão para novos provedores e limitações conhecidas
- [Validação manual](docs/validacao-manual.md): roteiro para conferir o MVP
