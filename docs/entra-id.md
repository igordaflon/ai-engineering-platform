# Login pelo Microsoft Entra ID

O painel usa o Entra ID para saber quem é cada pessoa e qual o seu papel. Os papéis são **app roles** do registro do aplicativo:

| App role (valor) | No painel | O que pode fazer |
|---|---|---|
| `ProductOwner` | Product Owner | Responder e fazer perguntas, editar a spec, pedir nova revisão ao agente |
| `TechLead` | Tech Lead | O mesmo da PO, mais assinar como Tech Lead, iniciar o desenvolvimento do que assinou e descartar specs |
| `Architecture` | Arquitetura | Assinar specs de criticidade média e alta |
| `Security` | Segurança | Assinar specs de criticidade alta |

Uma pessoa pode ter mais de um papel, mas assina uma spec uma vez só: cada papel exigido precisa de uma pessoa diferente. Quem entra sem nenhum desses papéis vê só um aviso e não acessa as specs.

O id de quem assina é o **object id** da pessoa no Entra ID, que não muda se o nome ou o e-mail mudarem. Ele fica gravado em cada assinatura e em cada evento da auditoria.

## 1. Registre o aplicativo

No [centro de administração do Entra](https://entra.microsoft.com), em *Identity > Applications > App registrations > New registration*:

- **Name:** AI Engineering Platform (ou o nome que preferir).
- **Supported account types:** *Accounts in this organizational directory only* (single tenant). O painel se recusa a subir com `common`, `organizations` ou `consumers`.
- **Redirect URI:** plataforma *Web*, `https://<endereço do painel>/signin-oidc`.

Depois de criar:

1. Em *Authentication*, adicione também `https://<endereço do painel>/signout-callback-oidc` como Redirect URI e, em *Implicit grant and hybrid flows*, marque **ID tokens**. O painel só faz login: ele não chama nenhuma API em nome da pessoa e não precisa de client secret.
2. Em *Overview*, anote o **Application (client) ID** e o **Directory (tenant) ID**.

Para testar o Entra ID localmente, use `https://localhost:7080/signin-oidc` e `https://localhost:7080/signout-callback-oidc`.

## 2. Crie os app roles

Em *App roles > Create app role*, crie os quatro papéis. O **Value** precisa ser exatamente o da tabela:

| Display name | Allowed member types | Value | Description |
|---|---|---|---|
| Product Owner | Users/Groups | `ProductOwner` | Escreve demandas, responde perguntas e edita specs |
| Tech Lead | Users/Groups | `TechLead` | Assina specs e inicia o desenvolvimento |
| Arquitetura | Users/Groups | `Architecture` | Assina specs de criticidade média e alta |
| Segurança | Users/Groups | `Security` | Assina specs de criticidade alta |

## 3. Atribua as pessoas

Em *Identity > Applications > Enterprise applications*, abra o aplicativo:

1. Em *Properties*, deixe **Assignment required?** em *Yes*. Assim, só quem tem um papel consegue entrar.
2. Em *Users and groups > Add user/group*, escolha a pessoa ou o grupo e o papel.

Atribuir grupos a app roles exige o Entra ID P1 ou superior. Sem ele, atribua pessoa por pessoa.

Uma mudança de papel vale no próximo login da pessoa. Para tirar o acesso na hora, remova a atribuição e revogue as sessões dela no Entra ID. O login no painel vale por `Authentication:SessionHours` sem uso.

## 4. Ative o claim auth_time

Em *Token configuration > Add optional claim*, escolha o tipo **ID** e marque **auth_time**.

Assinar, rejeitar, iniciar, descartar e rebaixar a criticidade exigem que a pessoa tenha digitado as credenciais nos últimos `Authentication:RecentSignInMinutes` minutos (10 por padrão). Com o `auth_time`, o painel sabe quando isso aconteceu de fato, inclusive num login por SSO. Sem ele, o painel só considera recente uma confirmação de identidade feita pelo botão **Confirmar identidade**, que pede a senha de novo (`prompt=login` e `max_age=0`).

## 5. Configure o painel

Os ids não são segredos, mas variam por ambiente. Use variáveis de ambiente ou User Secrets:

```
dotnet user-secrets set "AzureAd:TenantId" "<Directory (tenant) ID>" --project src/AIEngineeringPlatform.Web
dotnet user-secrets set "AzureAd:ClientId" "<Application (client) ID>" --project src/AIEngineeringPlatform.Web
```

Para usar o Entra ID localmente, rode fora do ambiente Development, ou defina `Authentication:Mode` como `EntraId`, porque o `appsettings.Development.json` liga os usuários fictícios:

```
$env:Authentication__Mode = "EntraId"
dotnet run --project src/AIEngineeringPlatform.Web --launch-profile https
```

Em produção:

- defina `ASPNETCORE_ENVIRONMENT=Production` (ou qualquer valor diferente de Development). O modo de usuários fictícios se recusa a subir fora do Development;
- sirva o painel por HTTPS. Fora do Development, o cookie de login só trafega por HTTPS, e o painel envia HSTS;
- configure `Automation:DashboardUrl` com o endereço público do painel, para os links nos comentários do Jira.

## Problemas comuns

| Sintoma | Causa provável |
|---|---|
| "Configuração inválida. O login usa o Entra ID e a configuração está incompleta" ao subir | `AzureAd:TenantId` ou `ClientId` vazio, ou tenant multi-organização |
| `AADSTS50011` no login | O Redirect URI do registro não é o endereço do painel com `/signin-oidc` |
| `AADSTS50105` no login | *Assignment required?* está ligado e a pessoa não tem nenhum papel atribuído |
| "Sua conta não tem papel na plataforma" | A pessoa entrou, mas o token veio sem `roles`: atribua um papel e peça para sair e entrar de novo |
| "Por segurança, esta ação exige que você tenha entrado nos últimos 10 minutos" mesmo logo depois de entrar | O claim `auth_time` não está ativo: use **Confirmar identidade** ou ative o claim |
