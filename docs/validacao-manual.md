# Roteiro de validação manual

Execute os comandos no PowerShell, na raiz do repositório, no modo Demo (sem custo de IA). Para não misturar dados de teste ao seu histórico, use um banco e uma pasta de cópias de trabalho separados:

```powershell
$env:Persistence__DatabasePath = "$env:TEMP\aiep-validacao.db"
$env:Squad__WorkspacesPath = "$env:TEMP\aiep-workspaces"
```

> **Atenção:** a CLI e o painel leem os mesmos User Secrets (`ai-engineering-platform-cli`). Se eles tiverem o token do Jira e `Automation:Repositories` de um projeto real, o painel mexe nesse projeto. Antes da parte 2, confira com `dotnet user-secrets list --project src/AIEngineeringPlatform.Web`.

Para os passos com repositório, você precisa de um repositório git local com um projeto .NET que compile e tenha testes. Ele também precisa de `.squad/constitution.md` (veja [templates/constitution.md](../templates/constitution.md)). Nos comandos abaixo, `<repo>` é a pasta dele.

## 1. CLI (simulação)

| # | Ação | Resultado esperado |
|---|---|---|
| 1 | `dotnet build` | Nenhum erro ou aviso |
| 2 | `dotnet test --project tests/AIEngineeringPlatform.Tests` | Todos os testes passam |
| 3 | `dotnet run --project src/AIEngineeringPlatform.Cli -- new "Implementar uma API para consulta de limite de crédito de um estabelecimento."` | Cinco etapas concluídas, identificadas como simuladas, sem repositório |
| 4 | `... -- history` | A execução aparece com 5/5 etapas |
| 5 | `... -- show 1` e `... -- show 1 --json` | Resultados de cada etapa, com provedor e modelo. No JSON, a entrada de cada agente contém os resultados anteriores |
| 6 | `... -- new "Implementar consulta de limite de crédito." --repo <repo>` | Seis etapas, com a verificação (build e testes passando) antes da revisão. O resumo mostra a branch `squad/...`, a cópia de trabalho e um commit |
| 7 | Na cópia de trabalho do passo 6: `git log -1 --stat` | Commit do autor "AI Squad" com `docs/squad/limitecredito.md`, sem `bin/` ou `obj/` |
| 8 | Em `<repo>`: `git status` e `git log` | Repositório original intocado |
| 9 | Defina `$env:AI__Demo__ForceChangesRequired = "true"` e repita o passo 6 | Nove etapas: a revisão pede ajustes, e seguem a correção, a verificação final e a revisão final |
| 10 | Remova a variável anterior. Defina `$env:AI__Demo__FailAgent = "Developer"` e repita o passo 3 | Duas etapas concluídas, a terceira com falha, e as demais não executadas |
| 11 | Remova a variável anterior. `... -- new --jira KAN-1` | Mensagem de uso: a CLI não aceita mais `--jira` nem `--pr` |
| 12 | Defina `$env:AI__Agents__QA__Provider = "Anthropic"` e repita o passo 3 | "A CLI só executa em modo de simulação", sem execução registrada |
| 13 | Troque para `$env:AI__Agents__QA__Provider = "Foundry"` e execute `history` | Mensagem de configuração inválida |
| 14 | Remova a variável anterior, execute sem argumentos, inicie uma demanda e pressione Ctrl+C | Execução registrada como cancelada, com retorno ao menu |

## 2. Painel sem Jira

Estes passos não alteram nada fora da máquina. A automação fica desligada, e o endereço do Jira aponta para uma porta fechada, para que nenhuma ação chegue ao Jira real:

```powershell
$env:Web__EnableAutomation = "false"
$env:Jira__BaseUrl = "http://127.0.0.1:9"
dotnet run --project src/AIEngineeringPlatform.Web --launch-profile https
```

| # | Ação | Resultado esperado |
|---|---|---|
| 15 | Abra https://localhost:7080 | Redireciona para `/login`, com o aviso de modo de desenvolvimento e os seis usuários fictícios |
| 16 | Entre como Paula (PO) | Visão geral com "Automação desligada". O cabeçalho mostra o nome, o papel e o selo "Desenvolvimento" |
| 17 | Marque "Incluir execuções simuladas" | As execuções da parte 1 aparecem nos indicadores, no gráfico por dia e no histórico |
| 18 | Clique numa linha do histórico | Detalhe com as etapas, a duração e o parecer da revisão. A URL ganha `?execucao=<id>` |
| 19 | Abra **Specs** | Lista vazia, com os filtros |
| 20 | Abra https://localhost:7080/login?returnUrl=//exemplo.com e entre | Volta para a visão geral do painel, e não para o outro site |
| 21 | Clique em **Sair** e abra https://localhost:7080/specs | Redireciona para o login |
| 22 | Encerre o painel. Execute `dotnet run --project src/AIEngineeringPlatform.Web --no-launch-profile --urls http://0.0.0.0:5081`, com `$env:ASPNETCORE_ENVIRONMENT = "Development"` | O painel registra um erro crítico e encerra: o modo de desenvolvimento só escuta em `localhost` |
| 23 | Defina `$env:ASPNETCORE_ENVIRONMENT = "Production"` e `$env:Authentication__Mode = "Development"`, e repita | O painel se recusa a subir: usuários fictícios só no ambiente Development |
| 24 | Remova `Authentication__Mode` e repita | "Configuração inválida", pedindo `AzureAd:TenantId` e `AzureAd:ClientId` |

Remova `ASPNETCORE_ENVIRONMENT` antes de seguir.

## 3. Fluxo completo com um projeto de teste do Jira

Estes passos movem cards e abrem PRs de verdade, ainda no modo Demo. Use:

- um projeto de teste no Jira (aqui, `TST`), com as colunas "Gerar spec", "Em especificação", "Aguardando aprovação", "Aprovada", "Em desenvolvimento", "Aguardando validação" e "Falha na IA";
- um repositório de teste no GitHub, com a constitution, clonado em `<repo>`;
- `JIRA_EMAIL`, `JIRA_API_TOKEN` e `GITHUB_TOKEN` de uma conta com acesso aos dois.

```powershell
Remove-Item Env:Web__EnableAutomation, Env:Jira__BaseUrl -ErrorAction SilentlyContinue
$env:Automation__Repositories__TST = "<repo>"
$env:Automation__PollIntervalSeconds = "10"
dotnet run --project src/AIEngineeringPlatform.Web --launch-profile https
```

Confirme na visão geral que a automação está ligada e que ela lista só o projeto `TST`.

| # | Ação | Resultado esperado |
|---|---|---|
| 25 | Crie no `TST` o card "Consultar limite de crédito do cliente", com "Critérios de aceite" e uma lista na descrição, e mova-o para "Gerar spec" | Em até 10 s, o card vai para "Em especificação" e recebe um comentário com o link da spec |
| 26 | Como Paula, abra a spec | "Aguardando respostas", com uma pergunta do agente e criticidade Alta (o card fala de crédito e cliente) |
| 27 | Responda à pergunta | A spec passa por clarify e quality e chega a "Aguardando assinaturas", pedindo Tech Lead, Arquitetura e Segurança. O card vai para "Aguardando aprovação" |
| 28 | Veja as abas **Quality**, **Revisões** e **Auditoria** | O relatório com a recomendação simulada, duas revisões com a diferença entre elas e cada evento em ordem |
| 29 | Como Tânia (Tech Lead e Arquitetura), assine como Tech Lead. Tente assinar de novo como Arquitetura | A primeira assinatura entra. A segunda é recusada: cada papel precisa de uma pessoa diferente |
| 30 | Como Sofia (Segurança), rejeite com um motivo | As assinaturas são invalidadas, e a spec volta ao clarify com o motivo e depois a "Aguardando assinaturas" |
| 31 | Assine como Tiago (Tech Lead), Arnaldo (Arquitetura) e Sofia (Segurança) | Na terceira assinatura, a spec fica "Aprovada", e o card vai para "Aprovada" |
| 32 | Como Teresa (Tech Lead que não assinou), abra a spec | Não há como iniciar: só um Tech Lead que assinou pode iniciar |
| 33 | Como Tiago, clique em **Iniciar** e confirme | "Em desenvolvimento". O card vai para "Em desenvolvimento" e, ao fim, para "Aguardando validação", com o link do PR |
| 34 | Abra o PR | Branch `squad/TST-<n>-...`, a seção "Spec aprovada" com as assinaturas, os critérios em caixas de seleção e o arquivo `specs/TST-<n>.md` no commit |
| 35 | Crie outro card, "Listar produtos em destaque", e leve-o até "Aprovada" | Criticidade Baixa: basta a assinatura do Tech Lead |
| 36 | Encerre o painel, defina `$env:AI__Demo__FailAgent = "QA"`, suba de novo e inicie a spec do passo 35 como o Tech Lead que assinou | O card vai para "Falha na IA", com a etapa QA e o erro, e a spec oferece **Tentar de novo** |
| 37 | Encerre, remova `AI__Demo__FailAgent`, suba de novo e clique em **Tentar de novo** | Nova execução com a mesma revisão, e o PR aberto |

### Proteções

| # | Ação | Resultado esperado |
|---|---|---|
| 38 | Abra a mesma spec em duas abas, como Paula. Edite e salve numa delas. Na outra, tente responder ou editar | A segunda aba avisa que a spec mudou e não grava nada sobre a versão antiga |
| 39 | Edite uma spec que já tem assinaturas | Nova revisão, todas as assinaturas invalidadas e a spec de volta ao quality |
| 40 | Encerre, defina `$env:Authentication__RecentSignInMinutes = "1"`, suba de novo, entre como Tiago, espere dois minutos e tente assinar | O painel pede **Confirmar identidade** antes de assinar. No modo de desenvolvimento, isso volta ao login |
| 41 | Crie um card "Sincronizar pedidos com o ERP" e espere "Aguardando assinaturas" (criticidade Média: Tech Lead e Arquitetura). Como Tiago, tente baixar para Baixa, com uma justificativa | Recusado: rebaixar dispensaria a Arquitetura, e só quem tem esse papel pode fazer isso |
| 42 | Como Arnaldo (Arquitetura), baixe para Baixa | A criticidade muda, a spec passa a pedir só o Tech Lead, e a auditoria registra quem mudou e por quê |

Ao terminar, feche os PRs, apague as branches de teste no GitHub e remova as variáveis:

```powershell
Remove-Item Env:Persistence__DatabasePath, Env:Squad__WorkspacesPath, Env:AI__Demo__FailAgent, Env:AI__Demo__ForceChangesRequired, Env:AI__Agents__QA__Provider, Env:Web__EnableAutomation, Env:Jira__BaseUrl, Env:ASPNETCORE_ENVIRONMENT, Env:Authentication__Mode, Env:Authentication__RecentSignInMinutes, Env:Automation__Repositories__TST, Env:Automation__PollIntervalSeconds -ErrorAction SilentlyContinue
```

O login pelo Entra ID segue o [guia de configuração](entra-id.md). Para validá-lo, repita os passos 25 a 33 com pessoas reais, cada uma com o seu papel.
