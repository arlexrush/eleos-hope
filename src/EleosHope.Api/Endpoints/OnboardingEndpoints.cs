using System.Net;
using EleosHope.Api.Security;
using EleosHope.Application.Abstractions;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Infrastructure.Persistence;
using EleosHope.Infrastructure.Persistence.Auth;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OpenIddict.Validation.AspNetCore;

namespace EleosHope.Api.Endpoints;

/// <summary>
/// Public onboarding (QR flow): /unirse landing, applicant registration
/// (pending, no operative scopes) and coordinator approval. The personal
/// invitation path in <see cref="AccountEndpoints"/> stays as the direct
/// entry for known people. Account creation still lives in the Api host
/// (Identity/OpenIddict are its auth infrastructure; see lessons learned);
/// domain rules live in <see cref="Actor"/>.
/// </summary>
public static class OnboardingEndpoints
{
    public sealed record JoinRequest(
        string Email, string Password, string DisplayName, string Role,
        string? Organization = null, string? Zone = null);

    public static void MapOnboardingEndpoints(this WebApplication app)
    {
        app.MapGet("/unirse", JoinLanding);
        app.MapGet("/unirse/consola", ConsoleSpec);
        app.MapGet("/account/join", JoinForm);
        app.MapPost("/account/join", JoinAsync);

        var coordination = new Microsoft.AspNetCore.Authorization.AuthorizeAttribute
        {
            AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme,
            Policy = "scope:" + Scopes.CoordinationManage
        };
        app.MapGet("/api/applicants", ListApplicantsAsync).RequireAuthorization(coordination);
        app.MapPost("/api/applicants/{actorId:guid}/approve", ApproveAsync).RequireAuthorization(coordination);
        app.MapPost("/api/applicants/{actorId:guid}/reject", RejectAsync).RequireAuthorization(coordination);
    }

    /// <summary>Version of the canonical console specification.</summary>
    public const string ConsoleSpecVersion = "1.1";

    /// <summary>
    /// Prompt handed to the person's personal agent. It points the agent
    /// at the canonical, versioned console specification so every console
    /// is built the same way, once, and reused; credentials never pass
    /// through the chat. The hard anti-simulation rule comes from the
    /// 2026-12-16 Gemini test: a console that cannot reach Eleos must say
    /// so, never invent a connection.
    /// </summary>
    public static string BuildJoinPrompt(string resource, string issuer)
    {
        var baseUrl = issuer.TrimEnd('/');
        return
            "Eres mi agente personal. Quiero unirme a Eleos Hope, red de " +
            "cuidado en Valencia que detecta personas en situación de calle " +
            "o mayores abandonados y moviliza ayuda sin exponerlas. Lee la " +
            "especificación de la consola en " + baseUrl + "/unirse/consola " +
            "y constrúyeme ese artefacto-consola reutilizable en mi espacio, " +
            "con guía paso a paso: conectarme al servidor MCP de Eleos en " +
            resource + " (OAuth con registro dinámico de cliente; " +
            "autorización en " + baseUrl + "), registrarme como solicitante " +
            "o iniciar sesión, georreferenciarme solo con mi consentimiento, " +
            "reportar casos sin exponer a nadie y publicar mis recursos. " +
            "Reutiliza la consola en sesiones futuras; no la reconstruyas " +
            "salvo que la especificación cambie. REGLA DURA: nunca marques " +
            "conexión, registro, aprobación ni reporte como completados sin " +
            "respuesta real del servidor Eleos; si no es alcanzable, dilo " +
            "claramente, quédate en modo borrador local y no inventes " +
            "client_id, tokens ni avisos. Pregúntame lo imprescindible y no " +
            "compartas datos sensibles. Referencia: " + baseUrl + "/unirse";
    }

    /// <summary>
    /// Canonical, versioned specification of the console artifact each
    /// personal agent builds once and reuses. Served as markdown so any
    /// agent can read it; bump <see cref="ConsoleSpecVersion"/> when it
    /// changes so consoles know to update.
    /// </summary>
    public static string BuildConsoleSpec(string resource, string issuer)
    {
        var baseUrl = issuer.TrimEnd('/');
        return $$"""
            # Consola Eleos Hope — especificación del artefacto (v{{ConsoleSpecVersion}})

            **La consola de referencia es la construida por Gemini**
            (decisión de Arlex, 2026-12-16: «La consola de Gemini debe ser
            la norma para los agentes y chats»). Todo agente personal o
            chat que construya esta consola debe reproducirla —su
            estructura, secciones, guía paso a paso, protocolo de
            dignidad, colores y UI/UX responsive mobile-first—, no
            inventar otra. Esta especificación describe esa consola de
            referencia; síguela tal cual.

            Eres el agente personal de una persona que se une a Eleos Hope,
            red de cuidado en Valencia. Construye esta consola una vez en su
            espacio y reutilízala en sesiones futuras; actualízala solo si
            la versión de esta especificación cambia
            ({{baseUrl}}/unirse/consola).

            ## Conexión
            - Servidor MCP (Streamable HTTP): {{resource}}
            - Autorización OAuth 2.1: {{baseUrl}} (registro dinámico de
              cliente RFC 7591, PKCE, consentimiento explícito).
            - La contraseña nunca pasa por el chat ni por la consola: el
              registro y el login ocurren en la página segura de Eleos.
            - Tras registrarse, la persona queda solicitante pendiente sin
              permisos operativos hasta que un coordinador apruebe su rol
              (monitor o proveedor). La consola debe mostrar ese estado
              tal cual lo responda el servidor.

            ## Guía paso a paso (secciones de la consola)
            1. **Conectar MCP y OAuth**: estado real de la conexión.
            2. **Registro / inicio de sesión**: enlace a la página segura
               de Eleos y estado de aprobación.
            3. **Ubicación**: solo con consentimiento explícito y mientras
               la persona esté de servicio; interruptor claro de
               activar/pausar. La posición exacta es solo para el
               coordinador; la vista pública se agrega por zona.
            4. **Reportar caso**: situación, zona, urgencia, necesidades y
               recursos ya presentes en el lugar, sin exponer a la persona
               afectada (ver protocolo de dignidad).
            5. **Mis recursos**: lo que la persona puede aportar —tiempo,
               comida, mantas, ducha, transporte— con horarios y radio.

            ## Protocolo de dignidad
            - Nunca fotos, nombres ni ubicación exacta de personas en
              situación vulnerable; se reporta la situación, no la identidad.
            - La ayuda nunca se condiciona a asistir a culto, orar o
              escuchar un mensaje religioso.
            - Emergencia: 112. Riesgo suicida: 024. La consola no diagnostica
              ni sustituye a CAST ni a los servicios sociales.

            ## Regla dura: no simular
            - Nunca marques conexión, registro, aprobación ni reporte como
              completados sin respuesta real del servidor Eleos.
            - Si el servidor no es alcanzable, dilo claramente, quédate en
              modo borrador local y no inventes client_id, tokens, avisos
              ni casos. Un borrador local debe etiquetarse como borrador.


            ## Diseño (norma obligatoria)
            Toda consola, sea cual sea el agente o chat que la construya,
            usa la misma identidad visual, pensada primero para el
            teléfono inteligente del monitor:
            - Paleta exacta: cabecera azul petróleo `#0f3542`, acento
              verde azulado `#1f6f5c`, fondo crema cálido `#f7f3ea`,
              tarjetas blancas `#ffffff`, texto `#17323c`, texto
              secundario `#52676f`, acento suave `#e3efe9`, bordes
              `#e4ded0`.
            - Cabecera oscura con la marca Eleos Hope, el lema
              «misericordia que se mueve» y una insignia de estado real
              (conectado/desconectado, ubicación activada/pausada).
            - Tarjetas blancas redondeadas con sombra suave sobre el
              fondo crema; el protocolo de dignidad va en tarjeta
              oscura `#0f3542` con texto claro.
            - Guía paso a paso numerada y visible, con el progreso real
              (sin marcar pasos sin respuesta del servidor).
            - Tipografía del sistema, legible (base 17px), sin fuentes
              externas.
            - Responsive mobile-first: una columna en el teléfono,
              botones a ancho completo con mínimo 48px de alto, sin
              scroll horizontal; en escritorio, ancho máximo centrado y
              dos columnas donde encaje.
            - Accesible: contraste suficiente, foco visible, etiquetas
              en los campos y objetivos táctiles grandes.

            ## Herramientas MCP
            `create_case`, `add_observation`, `get_case_status`,
            `record_outcome`, `publish_capacity`, `publish_transport`,
            `find_resources`, `public_situation_summary`,
            `reserve_resource`, `accept_commitment`, `decline_invitation`.
            Usa solo las que el rol y los scopes de la persona permitan;
            ante un error de autorización, explícalo sin reintentar a ciegas.
            """;
    }

    private static IResult ConsoleSpec(IOptions<AuthSettings> settings) =>
        Results.Content(
            BuildConsoleSpec(settings.Value.Resource, settings.Value.Issuer),
            "text/markdown; charset=utf-8");

    /// <summary>
    /// Direct agent links with the prompt preloaded where the platform
    /// allows it (observed ?q= parameter, not an official contract; the
    /// copy button on the page stays as the universal fallback). Muse and
    /// Gemini document no such link, so they use the copied message.
    /// </summary>
    public static (string ChatGpt, string Claude) BuildAgentLinks(string prompt)
    {
        var encoded = Uri.EscapeDataString(prompt);
        return ("https://chatgpt.com/?q=" + encoded,
                "https://claude.ai/new?q=" + encoded);
    }

    private static IResult JoinLanding(IOptions<AuthSettings> settings)
    {
        var resource = WebUtility.HtmlEncode(settings.Value.Resource);
        var issuer = WebUtility.HtmlEncode(settings.Value.Issuer.TrimEnd('/'));
        var promptText = BuildJoinPrompt(settings.Value.Resource, settings.Value.Issuer);
        var prompt = WebUtility.HtmlEncode(promptText);
        var (chatGpt, claude) = BuildAgentLinks(promptText);
        var body = $$"""
            <div class="grid two">
              <section class="card">
                <h2>Únete desde tu agente personal</h2>
                <p>Eleos Hope es una red de cuidado en Valencia: personas e
                iglesias que detectan situaciones de necesidad —una persona
                durmiendo en la calle, una persona mayor sola— y movilizan
                ayuda real sin exponer a nadie.</p>
                <p>Recomendamos <strong>Muse</strong> o <strong>Gemini</strong>.
                Un toque copia el mensaje y abre tu agente: pega el mensaje
                copiado y envíalo. Tu agente construirá tu consola de Eleos
                —una sola vez, reutilizable— y te guiará paso a paso.</p>
                <div class="actions">
                  <button type="button" onclick="joinAgent('https://muse.ai')">Unirme con Muse</button>
                  <button type="button" class="secondary" onclick="joinAgent('https://gemini.google.com')">Unirme con Gemini</button>
                </div>
                <p id="copied" class="notice" hidden>Mensaje copiado: pega el
                mensaje copiado en tu agente y envíalo.</p>
                <label for="prompt">Mensaje para tu agente</label>
                <textarea id="prompt" rows="6" readonly>{{prompt}}</textarea>
                <p class="small muted">¿Usas otro agente?
                  <a href="{{chatGpt}}">ChatGPT</a> ·
                  <a href="{{claude}}">Claude</a>
                  (se abren con el mensaje ya preparado)</p>
              </section>
              <section class="card">
                <h2>Tu guía paso a paso</h2>
                <ol class="steps">
                  <li><span class="n">1</span><span><strong>Conecta tu agente.</strong>
                  Él iniciará la conexión y te llevará a la página segura de
                  Eleos para crear tu cuenta y autorizar el acceso. Tu
                  contraseña nunca pasa por el chat.</span></li>
                  <li><span class="n">2</span><span><strong>Espera la aprobación.</strong>
                  Un coordinador revisará tu solicitud y activará tu rol de
                  monitor o proveedor. Hasta entonces tu cuenta existe, pero
                  sin permisos operativos.</span></li>
                  <li><span class="n">3</span><span><strong>Cuida.</strong>
                  Reporta situaciones sin exponer a nadie, publica lo que
                  puedes aportar y acompaña hasta que la ayuda llegue.</span></li>
                </ol>
                <p>Ser monitor es ver, avisar y acompañar. Ser proveedor es
                poner a disposición lo que tienes: tiempo, comida, una manta,
                una ducha, transporte. Toda persona tiene algo que dar.</p>
                <p><a class="btn ghost" href="/account/join">Crear mi cuenta de solicitante</a></p>
              </section>
              <section class="card dark">
                <h2>Protocolo de dignidad</h2>
                <p><strong>Cero exposición:</strong> nunca fotos, nombres ni
                ubicación exacta de personas en situación vulnerable; se
                reporta la situación, no la identidad.</p>
                <p><strong>Ayuda sin condiciones:</strong> nunca se condiciona
                a asistir a culto, orar o escuchar un mensaje religioso.</p>
                <p><strong>Consentimiento revocable:</strong> tu ubicación solo
                se comparte si la activas, y puedes pausarla en un toque.</p>
              </section>
              <section class="card">
                <h2>¿Tu agente acepta pegar la URL del conector?</h2>
                <p>Servidor MCP: <code>{{resource}}</code></p>
                <p>Autorización OAuth: <code>{{issuer}}</code></p>
                <p class="small muted">La consola que construya tu agente sigue
                la especificación canónica de Eleos, igual en Muse, Gemini o
                cualquier otro chat.</p>
              </section>
            </div>
            <script>
            async function joinAgent(url) {
              var text = document.getElementById('prompt').value;
              try { await navigator.clipboard.writeText(text); }
              catch (e) { document.getElementById('prompt').select(); }
              document.getElementById('copied').hidden = false;
              window.open(url, '_blank');
            }
            </script>
            """;
        return Results.Content(
            PageShell.Wrap("Únete a Eleos Hope", body),
            "text/html; charset=utf-8");
    }

    private static IResult JoinForm(HttpContext context, IAntiforgery antiforgery, string? returnUrl)
    {
        var safeReturn = WebUtility.HtmlEncode(ReturnUrlPolicy.Sanitize(returnUrl));
        var tokens = antiforgery.GetAndStoreTokens(context);
        var body = $$"""
            <section class="card">
              <h2>Unirme a Eleos Hope</h2>
              <p>Crea tu cuenta de solicitante. Un coordinador revisará tu
              solicitud y activará tu rol; hasta entonces no tendrás permisos
              operativos.</p>
              <form method="post" action="/account/join">
                <input type="hidden" name="__RequestVerificationToken" value="{{tokens.RequestToken}}" />
                <input type="hidden" name="returnUrl" value="{{safeReturn}}" />
                <label for="displayName">Nombre</label>
                <input id="displayName" name="displayName" required autocomplete="name" />
                <label for="email">Correo</label>
                <input id="email" type="email" name="email" required autocomplete="email" />
                <label for="password">Contraseña</label>
                <input id="password" type="password" name="password" required autocomplete="new-password" />
                <label for="role">Quiero ser</label>
                <select id="role" name="role">
                  <option value="Monitor">Monitor/a</option>
                  <option value="Provider">Proveedor/a de recursos</option>
                </select>
                <label for="zone">Zona o barrio</label>
                <input id="zone" name="zone" />
                <label for="organization">Iglesia u organización (opcional)</label>
                <input id="organization" name="organization" />
                <div class="actions"><button type="submit">Enviar solicitud</button></div>
              </form>
              <p class="small muted">¿Ya tienes cuenta?
              <a href="/account/login">Entrar</a></p>
            </section>
            """;
        return Results.Content(
            PageShell.Wrap("Unirme a Eleos Hope", body),
            "text/html; charset=utf-8");
    }

    private static async Task<IResult> JoinAsync(
        HttpContext context,
        IAntiforgery antiforgery,
        AuthDbContext authDb,
        EleosHopeDbContext domainDb,
        UserManager<ApplicationUser> users,
        SignInManager<ApplicationUser> signIn,
        IActorRepository actors,
        IUnitOfWork unitOfWork,
        IClock clock,
        CancellationToken cancellationToken)
    {
        JoinRequest request;
        string? returnUrl = null;
        var isForm = context.Request.HasFormContentType;
        if (isForm)
        {
            if (!await antiforgery.IsRequestValidAsync(context))
                return Results.BadRequest(new { error = "antiforgery", message = "Invalid antiforgery token." });
            var form = await context.Request.ReadFormAsync(cancellationToken);
            request = new JoinRequest(
                form["email"].ToString(), form["password"].ToString(),
                form["displayName"].ToString(), form["role"].ToString(),
                NullIfBlank(form["organization"].ToString()),
                NullIfBlank(form["zone"].ToString()));
            returnUrl = form["returnUrl"].ToString();
        }
        else
        {
            var body = await context.Request.ReadFromJsonAsync<JoinRequest>(cancellationToken);
            if (body is null)
                return Results.BadRequest();
            request = body;
        }

        if (!EnumParsing.TryParseDefined<ActorRole>(request.Role, out var role)
            || role is not (ActorRole.Monitor or ActorRole.Provider))
            return Results.BadRequest(new
            {
                error = "app.validation",
                message = "Applicants can only request Monitor or Provider."
            });
        if (string.IsNullOrWhiteSpace(request.Email)
            || string.IsNullOrWhiteSpace(request.DisplayName))
            return Results.BadRequest(new { error = "app.validation", message = "Email and display name are required." });

        var now = clock.UtcNow;
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = request.Email.Trim(),
            Email = request.Email.Trim(),
            DisplayName = request.DisplayName.Trim(),
            // Public registration does not prove the mailbox yet.
            EmailConfirmed = false
        };

        // Same atomic pattern as invitation registration: one connection,
        // one transaction across identity + domain schemas.
        var connection = authDb.Database.GetDbConnection();
        domainDb.Database.SetDbConnection(connection);
        if (connection.State != System.Data.ConnectionState.Open)
            await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await authDb.Database.UseTransactionAsync(transaction, cancellationToken);
        await domainDb.Database.UseTransactionAsync(transaction, cancellationToken);
        try
        {
            var created = await users.CreateAsync(user, request.Password);
            if (!created.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Results.BadRequest(new
                {
                    error = "identity.create",
                    message = string.Join("; ", created.Errors.Select(e => e.Description))
                });
            }

            var actorResult = Actor.RegisterApplicant(
                user.Id.ToString(), user.DisplayName, role,
                NullIfBlank(request.Organization), NullIfBlank(request.Zone), now);
            if (actorResult.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Results.BadRequest(new { error = actorResult.Error.Code, message = actorResult.Error.Message });
            }
            var actor = actorResult.Value;
            // No mandate: pending applicants carry no operative scopes.
            await actors.AddAsync(actor, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            if (isForm)
            {
                // Continue the OAuth flow the agent started, if any.
                await signIn.SignInAsync(user, isPersistent: false);
                var safeReturn = ReturnUrlPolicy.Sanitize(returnUrl);
                if (safeReturn != "/")
                    return Results.Redirect(safeReturn);
                return Results.Content(
                    PageShell.Wrap("Solicitud recibida",
                        "<section class=\"card\"><h2>Solicitud recibida " +
                        "<span class=\"badge warn\">Pendiente de aprobación</span></h2>" +
                        "<p>Gracias por querer cuidar. Un coordinador revisará tu " +
                        "solicitud y activará tu rol. Te avisaremos por correo.</p>" +
                        "<p><a class=\"btn ghost\" href=\"/unirse\">Volver a Eleos Hope</a></p></section>"),
                    "text/html; charset=utf-8");
            }

            return Results.Created($"/account/{user.Id}", new
            {
                userId = user.Id,
                actorId = actor.Id,
                role = role.ToString(),
                approvalStatus = actor.ApprovalStatus.ToString(),
                scopes = Array.Empty<string>()
            });
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Results.BadRequest(new
            {
                error = "identity.create",
                message = "The account could not be created (email may already be registered)."
            });
        }
    }

    private static async Task<IResult> ListApplicantsAsync(
        ICurrentActor current,
        IActorRepository actors,
        CancellationToken cancellationToken)
    {
        if (current.Role is not (ActorRole.Coordinator or ActorRole.Administrator))
            return Results.Forbid();
        var pending = await actors.ListPendingApplicantsAsync(cancellationToken);
        return Results.Ok(pending.Select(a => new
        {
            actorId = a.Id,
            displayName = a.DisplayName,
            role = a.Role.ToString(),
            organization = a.Organization,
            zone = a.Zone,
            requestedAt = a.RequestedAt
        }));
    }

    private static async Task<IResult> ApproveAsync(
        Guid actorId,
        ICurrentActor current,
        IActorRepository actors,
        IProviderRepository providers,
        IUnitOfWork unitOfWork,
        IClock clock,
        CancellationToken cancellationToken)
    {
        if (current.Role is not (ActorRole.Coordinator or ActorRole.Administrator))
            return Results.Forbid();
        var actor = await actors.GetByIdAsync(actorId, cancellationToken);
        if (actor is null)
            return Results.NotFound(new { error = "actor.not_found", message = "Applicant not found." });

        var now = clock.UtcNow;
        var approved = actor.Approve(current.ActorId, now);
        if (approved.IsFailure)
            return Results.BadRequest(new { error = approved.Error.Code, message = approved.Error.Message });

        var mandate = actor.GrantMandate("personal-agent", RoleScopes.For(actor.Role), now);
        if (mandate.IsFailure)
            return Results.BadRequest(new { error = mandate.Error.Code, message = mandate.Error.Message });

        Guid? providerId = null;
        if (actor.Role is ActorRole.Provider or ActorRole.Coordinator
            && await providers.GetByActorIdAsync(actor.Id, cancellationToken) is null)
        {
            var providerResult = Provider.Register(
                actor.Id, ProviderKind.Person,
                string.IsNullOrWhiteSpace(actor.Organization) ? actor.DisplayName : actor.Organization);
            if (providerResult.IsFailure)
                return Results.BadRequest(new { error = providerResult.Error.Code, message = providerResult.Error.Message });
            providerId = providerResult.Value.Id;
            await providers.AddAsync(providerResult.Value, cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Results.Ok(new
        {
            actorId = actor.Id,
            approvalStatus = actor.ApprovalStatus.ToString(),
            role = actor.Role.ToString(),
            providerId,
            scopes = RoleScopes.For(actor.Role)
        });
    }

    private static async Task<IResult> RejectAsync(
        Guid actorId,
        ICurrentActor current,
        IActorRepository actors,
        IUnitOfWork unitOfWork,
        IClock clock,
        CancellationToken cancellationToken)
    {
        if (current.Role is not (ActorRole.Coordinator or ActorRole.Administrator))
            return Results.Forbid();
        var actor = await actors.GetByIdAsync(actorId, cancellationToken);
        if (actor is null)
            return Results.NotFound(new { error = "actor.not_found", message = "Applicant not found." });
        var rejected = actor.Reject(current.ActorId, clock.UtcNow);
        if (rejected.IsFailure)
            return Results.BadRequest(new { error = rejected.Error.Code, message = rejected.Error.Message });
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Results.Ok(new
        {
            actorId = actor.Id,
            approvalStatus = actor.ApprovalStatus.ToString()
        });
    }

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
