# OnlineBookstore

**Author:** Noelia Kassandra Mendoza Jiler

**Course:** Distributed Applications

**Repository:** https://github.com/NoeliaMendoza/online-bookstore-secure-auth

OnlineBookstore is an ASP.NET Core MVC application using .NET 10, Razor, Bootstrap, Npgsql, PostgreSQL 16 and Docker Compose. Its existing catalog, purchases, transactional persistence, order history, notifications, resilience mechanisms and HTTP error handling support the token authentication activity.

## Local setup

Use PowerShell 7, the .NET 10 SDK, Docker Compose and PostgreSQL. Run commands from the directory containing `OnlineBookstore.csproj`.

```powershell
if (-not (Test-Path database/.env)) { Copy-Item database/.env.example database/.env }
if (-not (Test-Path .env)) { Copy-Item .env.example .env }
```

Set `POSTGRES_PASSWORD` in `database/.env`. For an existing database volume, retain its original password. The project uses the normalized [reference database](https://github.com/alomariaDev/online-bookstoreBD). Its schema, CSV files, import script and logical-deletion migration are in `database/`. Docker initializes them in order when the volume is empty.

```powershell
docker compose -p database --env-file database/.env -f database/docker-compose.yml up -d --wait postgres
dotnet restore
dotnet tool restore
dotnet dev-certs https --trust
```

Configure the existing PostgreSQL connection in the ignored project `.env` as `ConnectionStrings__Bookstore`, or retain the connection in .NET User Secrets. The connection format is `Host=localhost;Port=5432;Database=online_bookstorebd;Username=bookstore_user;Password=YOUR_LOCAL_PASSWORD`. Adjust the host, port, database, user and password to match your container. Comment out unused settings in `.env` so they do not override a User Secrets value.

```powershell
dotnet ef database update --context IdentidadDbContext -- --environment Development
dotnet run --launch-profile https
```

Open https://localhost:7276. The Identity migration adds account, role, login and claim tables to the existing database. The `http` profile remains available for previous workshop tests on port 5064. Use the HTTPS profile for the authentication activity.

The project loads `.env` through DotNetEnv before constructing the ASP.NET Core configuration. It preserves pre-existing process variables. Command-line settings have higher priority; environment variables override development User Secrets and JSON settings. The `__` separator represents a nested configuration key.

### Local JWT configuration

In the same PowerShell session as the application, configure a random 256-bit key without printing it:

```powershell
$env:Jwt__SigningKey = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
$env:Jwt__Issuer = 'online-bookstore-local'
$env:Jwt__Audience = 'online-bookstore-api'
$env:Jwt__ExpirationMinutes = '15'
```

Run the application from this session. Alternatively, generate the key once and store it privately in `.env` or User Secrets. A new key invalidates access tokens signed with the previous key. The expiry setting accepts 1–60 minutes. Local token generation is disabled when the key is missing. The application supports a local HS256 access token for the closed educational environment; Auth0 is the external authorization server.

### Google OpenID Connect

1. Open the [Google Cloud console](https://console.cloud.google.com/), configure Google Auth Platform branding, audience and test users, if required.
2. Create a **Web application** OAuth client and set its authorized redirect URI to `https://localhost:7276/signin-google`.
3. Set `Authentication__Google__ClientId` and `Authentication__Google__ClientSecret` in the ignored `.env` (or process environment). Restart OnlineBookstore.
4. Open https://localhost:7276/Identity/Account/Login and select **Continue with Google**. Complete the provider login and consent. When signing in for the first time, confirm account creation using the verified email.
5. Open **Profile** to see the available name, verified email and picture. Sign out and request `/Identity/Account/Profile` again to verify that a new bookstore session is required.

Google uses the authorization-code flow with PKCE, state and nonce, and the `openid`, `profile` and `email` scopes. The OIDC handler validates the ID token and requests UserInfo with the provider access token. The verified Google subject identifies the external login. The app keeps profile claims and establishes an ASP.NET Core Identity session.

### GitHub OAuth 2.0

1. Open [GitHub Developer Settings](https://github.com/settings/developers), select **OAuth Apps**, and register a new OAuth application.
2. Set the homepage URL to `https://localhost:7276/` and the authorization callback URL to `https://localhost:7276/signin-github`.
3. Generate a client secret. Set `Authentication__GitHub__ClientId` and `Authentication__GitHub__ClientSecret` privately, then restart OnlineBookstore.
4. Select **Continue with GitHub** on the sign-in page and authorize access. Confirm first-time account creation using the verified email. Open **Profile** and inspect the GitHub name, email and avatar. The server log records completion of the callback and authenticated profile retrieval without exposing the access token.
5. Sign out, revisit the protected profile, then sign in with GitHub again to verify the account link.

GitHub uses the OAuth authorization-code flow with PKCE and `read:user` and `user:email` scopes. Its access token is exchanged server-side and sent to GitHub `/user` and `/user/emails`. The API supplies the account ID, name or login, avatar and verified primary email. Unlike the Google OIDC flow, this GitHub OAuth application obtains the identity from the authenticated API response rather than an ID token.

Google and GitHub provider tokens are discarded after profile retrieval. The application persists provider keys and selected profile claims in Identity. If a verified provider email belongs to an existing account, sign in to that account and link the provider via **Profile → Manage linked accounts**, then sign out and sign in with that provider again. This prevents implicit account linking based solely on an email address.

### Auth0 external identity service

Use the [Auth0 Dashboard](https://manage.auth0.com/). Configure a tenant and at least one test user through its database connection or an enabled identity connection.

1. Under **Applications → Applications**, create a **Regular Web Application**. Set the allowed callback URL to `https://localhost:7276/signin-auth0` and allowed logout URLs to `https://localhost:7276/signout-callback-auth0` and `https://localhost:7276/Identity/Account/TokenLab`. Save the settings. Enable the test user connection for the application.
2. Under **Applications → APIs**, create an API named `OnlineBookstore API` with a distinct identifier such as `https://online-bookstore-api.example` and RS256 signing. Record the identifier exactly. It is the intended audience, separate from the web application's client ID. Set the access-token lifetime to 900 seconds for the lab.
3. In the API permissions tab, add `read:profile` and `read:orders`. Enable RBAC and **Add Permissions in the Access Token** in API settings. Under **Application Access**, find OnlineBookstore and edit its **User-Delegated Access**. Grant access, select both permissions, and save. The bookstore requires the granted scope and an entry in the Auth0 permissions claim.
4. Under **User Management → Roles**, create a reader role with `read:profile` only and an administrator role with both permissions. Assign them to distinct test users, or change one test user's role and obtain a fresh token after each change.
5. Set `Auth0__Domain` to the tenant's bare hostname, `Auth0__ClientId` and `Auth0__ClientSecret` to its web application credentials, and `Auth0__Audience` to the API identifier. Store values only in `.env` or the process environment. Restart OnlineBookstore.
6. Open **Token lab** or the sign-in page, choose the Auth0 sign-in action, authenticate, and return to Token authentication. The page shows the authenticated name/email and available test scenarios. Auth0's access token for the configured API is retained in a separate, encrypted, HttpOnly, Secure cookie ticket for the short Auth0 session. The server sends it as a bearer token to the API.
7. Choose **Access token** in the **Auth0** scenario group for both resources. The reader should get 200 for profile and 403 for orders. The administrator should get 200 for both. Choose **Modified signature** in the same group and expect 401. Sign out of Auth0, then send a request without an access token and expect 401.
8. For additional expiration evidence, temporarily set the Auth0 API token lifetime to 60 seconds, sign in again to obtain a fresh token, and verify that the same session's Auth0 access token request changes from 200 to 401 after 60 seconds. Restore the intended lifetime after capturing the evidence.

The bookstore uses Auth0's OIDC discovery and public signing keys to validate RS256 tokens. Auth0 handles user authentication, identity lifecycle, issuance and key publication. The bookstore retains responsibility for verifying incoming access tokens and enforcing resource permissions. Auth0's session is independent of local Identity sessions and does not automatically grant the local `Administrador` role.

### Observed Auth0 authorization results

Live HTTPS requests through Token lab using two separate Auth0 database test accounts on December 18, 2026 confirmed the following results.

| Test identity | Protected resource | Observed result |
| --- | --- | --- |
| Reader | `GET /api/secure/profile` | HTTP 200 OK |
| Reader | `GET /api/secure/orders` | HTTP 403 Forbidden |
| Administrator | `GET /api/secure/profile` | HTTP 200 OK |
| Administrator | `GET /api/secure/orders` | HTTP 200 OK |
| No access token | `GET /api/secure/profile` | HTTP 401 Unauthorized |

Both accounts signed in successfully and were assigned their respective roles directly in Auth0. The API uses RS256, a 900-second access token lifetime and per-application user-delegated access. Test account credentials and captured evidence are maintained privately for the assignment.

## Architecture and implementation

| File | Responsibility |
| --- | --- |
| `Program.cs` | Loads `.env`, registers Identity, provider schemes and JWT authentication, and orders authentication before authorization. |
| `Infraestructura/GoogleSignIn.cs` | Google authorization-code/OIDC setup, signed ID token validation and provider subject. |
| `Infraestructura/GitHubSignIn.cs` | GitHub authorization-code exchange and authenticated profile/email API calls. |
| `Infraestructura/ExternalSignIn.cs` | Supported providers, verified email, trusted avatar hosts and remote failure handling. |
| `Areas/Identity/Pages/Account/ExternalLogin.cshtml.cs` | Callback, account creation/linking, database transaction and sign-in. |
| `Areas/Identity/Pages/Account/Profile.cshtml` | Stored provider profile information. |
| `Infraestructura/LocalTokens.cs` | Local HS256 access token creation using a random environment-supplied key. |
| `Infraestructura/TokenAuthentication.cs` | Auth0 OIDC and cookie session, JWT handlers, issuer routing and scope policies. |
| `Controllers/SecureApiController.cs` | Protected account profile and aggregate order resources. |
| `Areas/Identity/Pages/Account/TokenLab.cshtml.cs` | Session checks, token acquisition, safe inspection and actual HTTPS requests. |
| `Areas/Identity/Pages/Account/Logout.cshtml.cs` | Local Identity session sign-out. |
| `Infraestructura/ManejoErroresHttp.cs` | Safe HTTP error responses and request correlation. |
| `.env.example`, `.gitignore` | Configuration contract and exclusion of private data. |

```mermaid
flowchart LR
    User[Browser] --> Web[OnlineBookstore MVC / Razor Pages]
    Web --> Google[Google OIDC]
    Web --> GitHub[GitHub OAuth and REST API]
    Web --> Auth0[Auth0 OIDC]
    Web --> Identity[ASP.NET Core Identity session]
    Identity --> DB[(PostgreSQL)]
    Identity --> Local[Local HS256 issuer]
    Local --> API[JWT protected API]
    Auth0 -->|RS256 access token| Web
    Web -->|HTTPS Bearer access token| API
    API --> Policies[Signature, lifetime, issuer, audience and scope]
    Policies --> DB
```

The backend selects the JWT handler using the untrusted issuer only as a routing hint. Each handler independently validates the signature with its own key and allowed algorithm, lifetime, issuer, audience and required subject/time claims. Access to a resource also requires the corresponding scope. Reading an unverified token preview grants no access. Local JWTs use the `at+jwt` type and have `sub`, `iss`, `aud`, `iat`, `exp`, `jti`, `nbf` and `scope` claims. The signature establishes integrity and issuer authenticity. JWT header and payload are Base64url-encoded and readable, so confidential data is excluded.

| Protected endpoint | Required permission |
| --- | --- |
| `GET /api/secure/profile` | `read:profile` |
| `GET /api/secure/orders` | `read:orders` |

Local customer accounts receive `read:profile`. The Identity user manager checks the current local `Administrador` role before issuing `read:orders`, `manage:catalog`, and `manage:orders`. Existing catalog, purchase and order workflows remain available subject to explicit backend authorization. The token authentication activity uses the JWT-protected routes.

## Functional evidence and reproducibility

### Browser test matrix

Open https://localhost:7276/Identity/Account/TokenLab. The page uses antiforgery-protected forms and a server-side HTTP client to make actual HTTPS requests. The API URL defaults to `https://localhost:7276/`; set `AuthenticationLab__ApiBaseUrl` to your fixed HTTPS origin if it differs. It displays HTTP status, response and a redacted JWT preview. Capture this evidence without opening developer tools containing cookies or credentials.

| Test | Identity / scenario | Resource | Expected status |
| --- | --- | --- | --- |
| JWT-01 | Signed out / Without access token | Profile | 401 |
| JWT-02 | Local reader / Local access token | Profile | 200 |
| JWT-03 | Malformed token | Profile | 401 |
| JWT-04 | Local token with modified signature | Profile | 401 |
| JWT-04b | Local token with modified subject and original signature | Profile | 401 |
| JWT-05 | Expired local token (Development) | Profile | 401 |
| JWT-06 | Local token with wrong issuer (Development) | Profile | 401 |
| JWT-07 | Local token with wrong audience (Development) | Profile | 401 |
| JWT-08 | Local reader / Local access token | Orders | 403 |
| JWT-09 | Local administrator / Local access token | Orders | 200 |
| JWT-10 | Sign out, then Without access token | Profile | 401 |
| AUTH0-01 | Auth0 reader / Auth0 access token | Profile | 200 |
| AUTH0-02 | Auth0 reader / Auth0 access token | Orders | 403 |
| AUTH0-03 | Auth0 administrator / Auth0 access token | Orders | 200 |
| AUTH0-04 | Auth0 token with modified signature | Profile | 401 |
| AUTH0-04b | Auth0 ID token sent to the API | Profile | 401 |
| AUTH0-05 | Auth0 session signed out / Without access token | Profile | 401 |

To assign the local administrator role, register a test account, then run this from a separate PowerShell session against the same database:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$email = Read-Host 'Email of the registered test account'
dotnet run --no-launch-profile -- --asignar-administrador $email
```

Sign out and sign in again to refresh the Identity session. Keep a second reader account without the role. The orders resource queries actual PostgreSQL order summaries. An HTTP 200 indicates successful authentication and authorization; 401 indicates missing, malformed or invalid credentials; 403 indicates an authenticated request missing the resource permission.

After sign-out the lab no longer has a token to send. The subsequent anonymous API call returns 401. A previously copied stateless bearer token could still work until its expiration; the present lab uses short lifetimes and does not implement a distributed revocation list. Google and GitHub may retain their own browser sessions after bookstore sign-out. Auth0 additionally uses its OIDC logout callback.

### Automated JWT check

```powershell
dotnet build
./scripts/Test-TokenAuthentication.ps1
```

The test script starts an isolated loopback app with a fresh random fixture key and tests the actual API middleware. It uses a dummy database connection because all tested requests complete before any database query. No credentials or raw tokens are printed. The test checks 200 for a valid reader token, 403 for insufficient scope, and 401 for missing, malformed, modified-signature, modified-payload, expired, wrong-issuer and wrong-audience tokens. External provider logins and successful order retrieval must be verified using the configured provider accounts and running database.

### Technical analysis for the report

1. **Authentication and authorization.** Identity establishes the user's session; `SecureApiController` requires a validated bearer principal and a resource-specific permission through `TokenAuthentication`. The reader's 200 profile response and 403 order response demonstrate that a valid identity has limited authority.
2. **OAuth 2.0 and OpenID Connect.** GitHub's OAuth flow provides delegated API access. Google and Auth0 add OIDC identity semantics, including an ID token validated against the provider's public keys and the client audience.
3. **ID token and access token.** The ID token describes authentication to the web client. The access token authorizes calls to the target resource server. The Auth0 ID-token scenario demonstrates audience separation when the API rejects a token addressed to the web client.
4. **JWT encoding and signing.** Base64url exposes the header and payload to inspection. The signature binds those segments to the signing key. The lab redacts the signature and credential, and changing the payload while retaining the original signature results in 401.
5. **JWT validation.** `TokenAuthentication` requires a signed token, allows the expected cryptographic algorithm, validates the signature, issuer, audience, expiry and lifetime, and checks the subject and issued-at claims. The authorization policy then checks the resource scope and Auth0 permissions where applicable.
6. **Modification and expiration.** A changed payload or signature fails integrity verification. An expired token fails the lifetime check even when its signature is authentic. Both cases return 401 in the integration test.
7. **Local and Auth0 JWTs.** `LocalTokens` signs HS256 JWTs using a private symmetric key that the application must safeguard. Auth0 signs RS256 JWTs with its private key and publishes public verification keys via discovery. The bookstore validates both using separate issuers and algorithms.
8. **Implemented security mechanisms.** PKCE, callback correlation and OIDC nonce protect the authorization-code flow. Verified email and explicit account linking reduce account takeover risks. Antiforgery-protected forms, HTTPS, short token lifetimes, safe logging, environment-supplied secrets, and backend authorization reduce credential exposure, CSRF, unauthorized API access and token misuse.
9. **Integration difficulties and resolution.** The original profile referenced obsolete Google claim members, causing compilation to fail. The profile now reads provider-specific stored claims for both Google and GitHub. A vulnerable transitive cryptography dependency was upgraded to version 10.0.16. The project built without errors or warnings, and ten isolated HTTP assertions passed. Provider registration, PostgreSQL access and end-to-end authentication still need actual configured-account evidence.

### Evidence checklist for the report

- Repository URL and project tree, plus `.env.example` and `git check-ignore` output.
- Google configuration (hide secret), consent, callback log, profile information, logout and subsequent redirect.
- GitHub OAuth app configuration (hide secret), consent, callback log confirming access-token acquisition and profile API call, profile information, logout and subsequent redirect.
- Local JWT preview, HTTP 200 plus 401 for missing, malformed, modified, expired, wrong issuer and wrong audience. Include 403 for the reader and 200 for the administrator.
- Auth0 application and API settings, assigned permissions, sign-in and authenticated profile, successful API calls, rejection for insufficient scope, rejection for modified token, and logout followed by 401.
- Use formatted source text with filenames, English captions and explanations. Show the observed status and why the server returned it. Exclude active tokens, secrets and private keys. Use the ESPE institutional report format and submit one PDF.

Verify secret exclusions without displaying values:

```powershell
git check-ignore -- .env .env.local database/.env secrets.json credentials.json private.key tokens.json
git ls-files -- .env .env.local database/.env secrets.json credentials.json private.key tokens.json
```

The first command should list the paths. The second should produce no output. If a credential was ever committed, remove it from tracking and rotate it. Review history as appropriate because deleting a working-tree file does not remove prior commits.

## Interface and local authorization

English is the default interface language for the activity. The language menu in the navigation header switches between English and Spanish and persists the preference in a culture cookie. Database values and token claim names retain their original meaning. For the English report, select English before collecting screenshots.

| Capability | Anonymous visitor | Customer | Administrator |
| --- | --- | --- | --- |
| Browse and search catalog | Yes | Yes | Yes |
| Purchase books | Sign-in required | Own account | Any customer |
| View order history and details | Sign-in required | Own orders only | All orders |
| Create, update or deactivate books | No | No | Yes |
| Administration, account roles and customer linking | No | No | Yes |
| Development Circuit Breaker controls | No | No | Yes |

The `customer_accounts` migration links ASP.NET Core Identity accounts to individual PostgreSQL customer records. A customer record is created on the first purchase. Existing customer records with matching emails are never linked automatically; an administrator may link a verified identity from **Administration → Manage accounts**. Direct order URLs are filtered by customer ID at the database layer. A regular customer cannot submit another customer's ID or trigger the failure simulator.

The first administrator is assigned with the existing `--asignar-administrador` command. Administrators can grant or remove administrator access for other accounts through the management screen. The current account cannot remove its own administrator access. API write routes require `manage:catalog` or `manage:orders`; the order lookup API requires `read:orders`. Auth0 access remains governed by its independent configured scopes and permissions. The public catalog read endpoint is available without credentials.

The responsive interface was checked using a disposable PostgreSQL database and synthetic accounts. English and Spanish headings rendered successfully across the catalog, create/edit forms, purchase, orders, administration, account management, Circuit Breaker, profile, linked accounts, Token lab, sign-in, registration and logout. At a 390-pixel mobile viewport, the navigation collapses and table rows become cards. Desktop layouts were checked at 1280 pixels. A real customer purchase reduced stock, while a manipulated customer ID still created an order for the authenticated customer's own record. Administrator role grant and revocation were verified, including 403 access denial after revocation. Spanish validation messages and API error responses were also verified. The isolated JWT test suite returned all 14 expected statuses, including rejection of anonymous writes and insufficient privileges.

For the previous API laboratory scripts, sign in as a local administrator, open **Token lab**, select **Download private test token**, and save `tokens.txt` beside the project file. These scripts accept `-AccessTokenPath` when the file is stored elsewhere. Keep it private and out of screenshots and Git; it expires according to the JWT lifetime.

Run the current Identity migration again before using the updated roles and order ownership:

```powershell
dotnet ef database update --context IdentidadDbContext -- --environment Development
```

## Existing workshop functionality

The earlier lab continues to support the following scenarios.

- CRUD and ACID: create a book with stock 5, purchase two units, confirm stock 3, simulate a failure before commit, confirm stock and order counts remain unchanged, and logically deactivate the book while retaining previous order history.
- Concurrency: create a fresh book with stock 1 and run `./scripts/Probar-Concurrencia.ps1 -LibroId <id> -UrlBase https://localhost:7276`. One purchase commits and the other fails due to insufficient stock.
- Persistence: run `./scripts/Probar-PersistenciaApi.ps1 -UrlBase https://localhost:7276` against the demonstration database. It verifies a duplicate ISBN conflict and two competing purchase requests. Confirm a committed order remains after restarting PostgreSQL and MVC.
- SOLID: `CompraPostgres` owns persistence, `CompraService` invokes registered observers, `NotificacionAdapter` and `NotificadorConsola` share `INotificadorCompra`, the catalog contracts expose their consumer's required methods, and the service depends on interfaces. Set `Notificaciones__Canal=Consola` to switch the notification channel.
- Proxy, Observer and Adapter: the purchase proxy intercepts the call, the transaction commits, and the audit/notification observers receive the confirmed order. Rolled-back transactions produce no confirmation event.
- Circuit Breaker: open `/DemoCircuito` in Development. Fail three provider calls, verify OPEN and a blocked call, wait 10 seconds, then trigger HALF-OPEN. Recover the provider and verify CLOSED after a successful probe.
- HTTP errors: `/api/compras` limits each IP to five requests per 30 seconds. The prior error handler covers 400 validation, 404 missing resources, 405 method, 409 conflicts, 415 media type, 429 rate limiting, 500 unexpected/rollback, 502 invalid provider response, 503 database/provider/circuit unavailable, and 504 provider timeout. Responses include a request ID for log correlation.
- Separate provider simulator: run `dotnet run --no-launch-profile -- --simulador-proveedor` in one terminal, set `Proveedor__Url=http://127.0.0.1:5071` and run MVC in another, then change the simulator mode using `PUT /modo/invalido`, `/modo/lento`, `/modo/caido` or `/modo/normal` and call `POST /api/notificaciones/prueba`. Its `/estado` endpoint reports the received-call count.
- Administrative UI: the original `/Administracion` web route remains restricted to the local `Administrador` role. Its former Development-only API accepts the independently configured `AccesoLaboratorio__TokenLector` and `AccesoLaboratorio__TokenAdministrador` 64-character hexadecimal test values. The current assignment uses signed JWTs on `/api/secure/*`.

If the original database backup is available locally, restore it into a new empty PostgreSQL database using `pg_restore --no-owner --no-privileges --exit-on-error` and change the connection string to the restored database. Preserve the original database volume.

## References

- [Google OpenID Connect](https://developers.google.com/identity/openid-connect/openid-connect)
- [GitHub OAuth application authorization](https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps)
- [GitHub authenticated user API](https://docs.github.com/en/rest/users/users#get-the-authenticated-user)
- [Auth0 ASP.NET Core authentication](https://developer.auth0.com/resources/code-samples/web-app/aspnet-core/basic-authentication)
- [Auth0 RBAC configuration](https://auth0.com/docs/get-started/apis/enable-role-based-access-control-for-apis)
- [ASP.NET Core JWT bearer authentication](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/configure-jwt-bearer-authentication?view=aspnetcore-10.0)
- [ASP.NET Core OpenID Connect](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/configure-oidc-web-authentication)
- [OpenID Connect Core](https://openid.net/specs/openid-connect-core-1_0.html)
- [RFC 6749 — OAuth 2.0](https://www.rfc-editor.org/rfc/rfc6749)
- [RFC 7519 — JSON Web Token](https://www.rfc-editor.org/rfc/rfc7519)
