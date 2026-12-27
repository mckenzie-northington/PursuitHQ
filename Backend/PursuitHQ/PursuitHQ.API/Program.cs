using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.OpenApi;
using Npgsql;
using PursuitHQ.API.Data;
using PursuitHQ.API.DTOs;
using PursuitHQ.API.Models;
using PursuitHQ.API.Services;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------------------
// Database
// ---------------------------------------------------------------------------
var database = new NpgsqlConnectionStringBuilder(
    builder.Configuration.GetConnectionString("DefaultConnection"));

// Per copy of the API. The driver's default of 100 is about all a small
// database accepts in total, so a second copy would be refused connections.
// Each is held only while a query runs, never during an AI call, so this many
// go a long way. "Maximum Pool Size" in the connection string overrides it.
if (!database.ContainsKey("Maximum Pool Size")) database.MaxPoolSize = 30;

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(database.ConnectionString));

// The keys that sign password reset and verification links. In the database,
// because by default they live in the container: every deploy would break the
// links already sent, and one copy of the API would reject another's.
builder.Services.AddDataProtection()
    .SetApplicationName("PursuitHQ")
    .Services.AddOptions<KeyManagementOptions>()
    .Configure<IServiceScopeFactory>((options, scopes) =>
        options.XmlRepository = new DataProtectionKeyStore(scopes));

// ---------------------------------------------------------------------------
// Identity - accounts, password hashing, lockout policy
// ---------------------------------------------------------------------------
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.Password.RequiredLength = 8;
    options.Password.RequireDigit = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireNonAlphanumeric = false;

    options.User.RequireUniqueEmail = true;

    // The "login screen with attempts" requirement.
    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);

    // Verification links get their own provider so they can last three days
    // while password reset links keep their one hour. See
    // EmailConfirmationTokenProvider.
    options.Tokens.EmailConfirmationTokenProvider =
        EmailConfirmationTokenProvider<ApplicationUser>.ProviderName;
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders()
.AddTokenProvider<EmailConfirmationTokenProvider<ApplicationUser>>(
    EmailConfirmationTokenProvider<ApplicationUser>.ProviderName);

// Password reset links expire after an hour. Identity's default is a day,
// which is a long time for a link that can take over an account - and if it
// expires before you get to it, asking for another one costs nothing.
builder.Services.Configure<DataProtectionTokenProviderOptions>(options =>
{
    options.TokenLifespan = TimeSpan.FromHours(1);
});

// ---------------------------------------------------------------------------
// JWT authentication
//
// AddIdentity above would default to cookie authentication, which is wrong for
// an API consumed by a separate frontend. Setting the default schemes here
// makes JWT the way requests are authenticated.
// ---------------------------------------------------------------------------
var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException(
        "Jwt:Key is not configured. Run: dotnet user-secrets set \"Jwt:Key\" \"<32+ character random string>\"");

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = builder.Configuration["Jwt:Issuer"] ?? "PursuitHQ",
        ValidAudience = builder.Configuration["Jwt:Audience"] ?? "PursuitHQClient",
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),

        // Without this, tokens stay valid up to 5 minutes past expiry.
        ClockSkew = TimeSpan.Zero
    };
});

builder.Services.AddAuthorization();

// ---------------------------------------------------------------------------
// Application services
// ---------------------------------------------------------------------------
builder.Services.AddScoped<ITokenService, TokenService>();

// File storage for study materials. Bound from the "FileStorage" section of
// appsettings.json. Swapping to cloud storage later means registering a
// different IFileStorageService here and changing nothing else.
builder.Services.Configure<FileStorageOptions>(
    builder.Configuration.GetSection(FileStorageOptions.SectionName));
// Object storage when it is fully configured, local disk otherwise.
//
// A fallback rather than a hard failure on purpose: local development has no
// bucket, and a half-configured one in production should degrade to something
// that works while you fix it, not refuse to start. The log line says which was
// chosen, because silently writing to the wrong place is the bad outcome here.
var storageOptions = new FileStorageOptions();
builder.Configuration.GetSection(FileStorageOptions.SectionName).Bind(storageOptions);

if (storageOptions.UsesObjectStorage)
{
    builder.Services.AddSingleton<IFileStorageService, S3FileStorageService>();
}
else
{
    builder.Services.AddScoped<IFileStorageService, LocalFileStorageService>();
}

// Pulls text out of PDF, DOCX, PPTX, and XLSX uploads. Powers the text
// preview now, and the AI study tools later.
builder.Services.AddScoped<ITextExtractionService, TextExtractionService>();

// What copies of the API share: limits counted once, and background jobs done
// once. Both keep their state in the database.
builder.Services.AddSingleton<SharedCounter>();
builder.Services.AddSingleton<JobLock>();

// AI. Everything that talks to Gemini goes through IAiService, so the provider
// can change in one place. A typed HttpClient gives pooling and a timeout.
builder.Services.Configure<AiOptions>(
    builder.Configuration.GetSection(AiOptions.SectionName));
builder.Services.AddHttpClient<IAiService, GeminiAiService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(90);
});

// Study tools sit on top of IAiService: that one knows how to reach Gemini,
// this one knows what to ask it and what a usable answer looks like.
builder.Services.AddScoped<IStudyToolAiService, StudyToolAiService>();
builder.Services.AddScoped<IStudyChatService, StudyChatService>();
builder.Services.AddScoped<IHomeworkAiService, HomeworkAiService>();

builder.Services.AddScoped<PhoneUploads>();

// The merged calendar feed. Scoped, because it holds a DbContext - and because
// the calendar page and the dashboard must not answer differently.
builder.Services.AddScoped<IUserClock, UserClock>();
builder.Services.AddScoped<IConnectionService, ConnectionService>();
builder.Services.AddScoped<IProfilePhotoService, ProfilePhotoService>();
builder.Services.AddScoped<ICalendarFeedService, CalendarFeedService>();
builder.Services.AddScoped<IResumeAiService, ResumeAiService>();
builder.Services.AddScoped<ISyllabusAiService, SyllabusAiService>();

// Email. Which implementation is registered depends on whether a key exists,
// so the reminder pipeline can be built and tested in full before a domain is
// bought - and so a misconfigured server prints emails rather than silently
// dropping them. Resend rejects any from-address on a domain you have not
// verified, which is why FromAddress counts as configuration too.
builder.Services.Configure<EmailOptions>(
    builder.Configuration.GetSection(EmailOptions.SectionName));

var emailReady =
    !string.IsNullOrWhiteSpace(builder.Configuration["Email:ApiKey"])
    && !string.IsNullOrWhiteSpace(builder.Configuration["Email:FromAddress"]);

if (emailReady)
{
    builder.Services.AddHttpClient<IEmailService, ResendEmailService>(client =>
    {
        client.BaseAddress = new Uri("https://api.resend.com/");
        client.Timeout = TimeSpan.FromSeconds(30);
    });
}
else
{
    builder.Services.AddSingleton<IEmailService, ConsoleEmailService>();
}

// Signs the no-login unsubscribe links in email footers. Singleton because it
// holds nothing per request - it derives its key from configuration each time
// it signs, so rotating Jwt:Key invalidates old links along with old sessions,
// which is the behaviour you want from a rotation.
builder.Services.AddSingleton<UnsubscribeTokens>();

// Composes every outgoing email, so the footer rules live in one place rather
// than in each notifier.
builder.Services.AddSingleton<EmailComposer>();

// Confirmation emails are queued from inside a request and sent afterwards,
// so adding a course never waits on the email provider.
builder.Services.AddSingleton<EmailQueue>();
builder.Services.AddSingleton<IEmailQueue>(sp => sp.GetRequiredService<EmailQueue>());
builder.Services.AddHostedService<EmailQueueWorker>();
builder.Services.AddScoped<ICreationNotifier, CreationNotifier>();
builder.Services.AddScoped<IAccountNotifier, AccountNotifier>();

// Same idea for messages: queued after the message is safely saved, so the
// send never waits on an email provider and never fails because of one.
builder.Services.AddScoped<IMessageNotifier, MessageNotifier>();

// Connection requests and group invitations. Same queue, no throttle - these
// are single events that need an answer, not a stream.
builder.Services.AddScoped<IRequestNotifier, RequestNotifier>();

// Who is owed a reminder, and the record that stops it being sent twice.
// Scoped, because it holds a DbContext.
builder.Services.AddScoped<INotificationService, NotificationService>();

// Runs the above on a timer inside the API. At deployment this is replaced by
// an external cron calling a secured endpoint - the reminder logic does not
// change, because none of it lives in the timer.
builder.Services.AddHostedService<ReminderBackgroundService>();

// Plans and AI credits. Limits, models and output caps all come from the
// "Plans" section. Credits are counted in the database, atomically, so they
// survive restarts and hold across more than one instance.
//
// AiCallGate is per request: EntitlementService opens it when a credit is
// reserved, and GeminiAiService refuses to call the model while it is closed.
builder.Services.Configure<PlanOptions>(
    builder.Configuration.GetSection(PlanOptions.SectionName));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<AiCallGate>();
builder.Services.AddScoped<IEntitlementService, EntitlementService>();

// ---------------------------------------------------------------------------
// Billing (Stripe)
//
// Off unless Billing__Enabled is true; the app runs without Stripe. When it
// is on, a missing or wrong setting stops startup rather than surfacing as a
// failed checkout later - and a live key is refused unless
// Billing__AllowLiveKeys is set on purpose. Only names are reported, never
// values.
// ---------------------------------------------------------------------------
var billingOptions = BillingOptions.From(builder.Configuration);
var billingProblems = billingOptions.Problems();
if (billingProblems.Count > 0)
{
    throw new InvalidOperationException(
        "Billing is enabled but not set up correctly:\n  - " + string.Join("\n  - ", billingProblems));
}

builder.Services.AddSingleton(billingOptions);
if (billingOptions.Enabled)
{
    builder.Services.AddSingleton<IStripeGateway, StripeGateway>();
}
else
{
    builder.Services.AddSingleton<IStripeGateway, DisabledStripeGateway>();
}
builder.Services.AddScoped<IBillingService, BillingService>();

// ---------------------------------------------------------------------------
// Controllers and Swagger
// ---------------------------------------------------------------------------
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "PursuitHQ API",
        Version = "v1",
        Description = "Student success platform: academics, study tools, internships, and career growth."
    });

    // Adds the "Authorize" button to Swagger so protected endpoints can be
    // tested with a real token.
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Paste your JWT here. Swagger adds the \"Bearer \" prefix for you."
    });

    // Microsoft.OpenApi 2.x: schemes are referenced with
    // OpenApiSecuritySchemeReference rather than the old Reference property.
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecuritySchemeReference("Bearer", document),
            new List<string>()
        }
    });
});

// ---------------------------------------------------------------------------
// CORS - the Next.js frontend will need this
// ---------------------------------------------------------------------------
// Read from configuration so a deployed frontend can be allowed without a code
// change. Both shapes work, because hosting panels differ: one comma-separated
// value (Cors__AllowedOrigins="https://a.com,https://www.a.com") or indexed keys
// (Cors__AllowedOrigins__0, __1). Localhost only when nothing is configured.
var originList = builder.Configuration["Cors:AllowedOrigins"];

var allowedOrigins = string.IsNullOrWhiteSpace(originList)
    ? builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    : originList.Split(',', StringSplitOptions.RemoveEmptyEntries
                          | StringSplitOptions.TrimEntries);

if (allowedOrigins is null || allowedOrigins.Length == 0)
{
    allowedOrigins = new[] { "http://localhost:3000" };
}

// ---------------------------------------------------------------------------
// Rate limiting
// ---------------------------------------------------------------------------
//
// The global limit is deliberately generous, because messaging polls: one
// person with one conversation open makes roughly 24 requests a minute without
// doing anything unusual, and somebody with four tabs open is near a hundred.
// A limit tuned for a normal REST app would spend its time rejecting ordinary
// use, and a limit that fires on ordinary use gets raised until it means
// nothing. Reduce this once SignalR replaces the polling.
//
// Signed-in requests are counted per user so that one person on a busy campus
// network cannot exhaust everyone else's allowance; anonymous ones fall back to
// the IP, which is accurate here only because the forwarded-headers middleware
// below runs first.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? context.Connection.RemoteIpAddress?.ToString()
                ?? "anonymous",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 300,
                Window = TimeSpan.FromMinutes(1)
            }));

    // The limits below protect accounts and money, so they are counted in the
    // database and hold across every copy of the API. The one above only stops
    // a flood, runs on every request, and stays in memory: with two copies it
    // is twice as generous, which does no harm.
    static RateLimitPartition<string> Shared(
        HttpContext context, string policy, bool byUser, int limit, TimeSpan window)
    {
        var who = (byUser ? context.User.FindFirstValue(ClaimTypes.NameIdentifier) : null)
            ?? context.Connection.RemoteIpAddress?.ToString()
            ?? "anonymous";

        var counter = context.RequestServices.GetRequiredService<SharedCounter>();
        return RateLimitPartition.Get(who, _ => new SharedRateLimiter(counter, policy, who, limit, window));
    }

    // Sign-in, registration and password reset, by IP rather than by user -
    // the whole point is to limit somebody working through a list of accounts
    // they do not own. Identity's five-attempt lockout protects one account;
    // this protects every account at once.
    options.AddPolicy("auth", context =>
        Shared(context, "auth", byUser: false, 20, TimeSpan.FromMinutes(15)));

    // AI endpoints, by user.
    //
    // These are the only requests in PursuitHQ that cost money per call and
    // take seconds rather than milliseconds, so they get their own ceiling
    // instead of sharing the generous global one tuned for message polling.
    //
    // A burst guard, not a bill guard: it stops one person hammering the
    // endpoint. Four controls stack:
    //
    //   this limiter          - burst protection per user
    //   EntitlementService    - monthly / one-time credits per student, in
    //                           the database, atomic
    //   FreeMonthlyBudgetUsd  - a ceiling on what all free users together
    //                           can spend in a month
    //   Google Cloud quota    - the provider's own ceiling, and the only one
    //                           that holds if everything above is wrong
    //
    // The window is deliberately short. A student who has genuinely run out
    // of credits is told so by EntitlementService, with a real message - not
    // left guessing at a 429.
    // Resending the verification email, by user. Each one is a real email
    // against the provider's daily allowance, so a handful an hour is plenty.
    options.AddPolicy("verify-email", context =>
        Shared(context, "verify-email", byUser: true, 3, TimeSpan.FromHours(1)));

    // Group invite links, by IP: the preview is anonymous. Tokens are 256
    // random bits, so this is not what stops guessing - it stops one client
    // hammering the lookup.
    options.AddPolicy("invite", context =>
        Shared(context, "invite", byUser: false, 30, TimeSpan.FromMinutes(10)));

    // Photos sent from a phone by QR code, by IP: the phone is not signed in.
    // Roomy, because a whole campus can share one address, and the code is
    // what actually keeps strangers out.
    options.AddPolicy("phone-upload", context =>
        Shared(context, "phone-upload", byUser: false, 100, TimeSpan.FromMinutes(10)));

    // Starting checkout or opening the portal, by user. Each one is a Stripe
    // API call; a person needs a handful, not dozens.
    options.AddPolicy("billing", context =>
        Shared(context, "billing", byUser: true, 20, TimeSpan.FromMinutes(10)));

    options.AddPolicy("ai", context =>
        Shared(context, "ai", byUser: true, 8, TimeSpan.FromMinutes(5)));
});

builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod());
});

// Two checks on purpose.
//
// "/health" answers without touching anything. It is what the keep-warm ping
// hits every few minutes, and it must stay cheap: a health check that queries
// the database would keep the database awake too, and on a plan that bills by
// compute-hour and sleeps when idle, that ping alone would spend the monthly
// allowance on proving the app is alive.
//
// "/health/ready" does check the database, for when you actually want to know.
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database", tags: new[] { "ready" });

var app = builder.Build();

// ---------------------------------------------------------------------------
// Apply schema migrations at startup.
//
// A managed database starts out empty. Nothing else in the deployment pipeline
// runs "dotnet ef database update", so without this the app boots fine and
// connects fine - which is exactly why /health/ready reports Healthy against an
// empty database - and then throws on the first real query because no tables
// exist. Applying migrations here keeps the deployed schema in step with the
// code that was just deployed, with no manual step to forget.
//
// Several copies may start together, so one migrates while the others wait.
// EF's own lock is not enough: two copies starting on an empty database did
// collide. This one is held by a transaction on its own connection, which also
// works through a connection pooler.
//
// What a migration must still not do is break the version that is running until
// the deploy finishes, so drop a column one release after the code stops using
// it.
// ---------------------------------------------------------------------------
using (var migrationScope = app.Services.CreateScope())
{
    var migrationDb = migrationScope.ServiceProvider
        .GetRequiredService<ApplicationDbContext>();

    await using var gate = new NpgsqlConnection(database.ConnectionString);
    await gate.OpenAsync();
    await using var held = await gate.BeginTransactionAsync();

    // Any fixed number will do, as long as nothing else uses it.
    await using var wait = new NpgsqlCommand("SELECT pg_advisory_xact_lock(7203111)", gate, held)
    {
        CommandTimeout = 300
    };
    await wait.ExecuteNonQueryAsync();

    await migrationDb.Database.MigrateAsync();
    app.Logger.LogInformation("Database migrations applied.");
}

// First in the pipeline, before anything reads the scheme or the client address.
//
// A host like Render terminates TLS at its edge and forwards plain HTTP to the
// container. Without this the app believes every request arrived over HTTP,
// UseHttpsRedirection redirects it, the edge forwards the retry as HTTP again,
// and the browser gives up on a redirect loop. The Known* lists are cleared
// because they default to loopback only, which would ignore the proxy's headers
// entirely - safe here because the only route in is the host's own proxy.
var forwarded = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
};

forwarded.KnownNetworks.Clear();
forwarded.KnownProxies.Clear();

app.UseForwardedHeaders(forwarded);

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    // In production an unhandled exception becomes the same error shape as
    // every other failure, rather than whatever the framework would otherwise
    // return - and never a stack trace.
    app.UseExceptionHandler("/error");
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseCors("Frontend");

// Order matters: authentication (who are you?) before authorization (are you allowed?).
app.UseAuthentication();
app.UseAuthorization();

// After authentication, so a signed-in request is counted against the user
// rather than against whatever address it arrived from.
app.UseRateLimiter();

if (storageOptions.UsesObjectStorage)
{
    app.Logger.LogInformation(
        "File storage: object storage, bucket \"{Bucket}\" at {Endpoint}.",
        storageOptions.Bucket,
        storageOptions.ServiceUrl);
}
else if (storageOptions.ConfigurationProblem is string problem)
{
    // A warning, not information. Object storage was asked for and could not be
    // built, so this is a deployment that will accept uploads and lose them on
    // the next restart. Saying which setting is wrong turns a day of guessing
    // into a one-line fix.
    app.Logger.LogWarning(
        "File storage: falling back to local disk because {Problem}. "
        + "Uploads will NOT survive a restart on an ephemeral host.",
        problem);
}
else
{
    app.Logger.LogInformation(
        "File storage: local disk (files will not survive a restart on an ephemeral host).");
}

// ---------------------------------------------------------------------------
// Prove the storage actually works, at startup, once.
//
// Saying which provider was selected is not the same as saying it works, and
// that gap cost a day: the log cheerfully announced "object storage, bucket
// ..." while every upload was being refused. Configuration being present is not
// evidence that it is correct.
//
// Read and write are probed separately because they fail for unrelated reasons
// - see the comment on S3FileStorageService.CheckAsync. Never fatal: a broken
// bucket should not stop the rest of the app serving, it should complain
// loudly in the place somebody will look.
// ---------------------------------------------------------------------------
using (var storageScope = app.Services.CreateScope())
{
    var storage = storageScope.ServiceProvider.GetRequiredService<IFileStorageService>();

    var problem = await storage.CheckAsync();

    if (problem is null)
    {
        app.Logger.LogInformation("File storage write-check passed.");
    }
    else
    {
        app.Logger.LogError("File storage write-check FAILED: {Problem}", problem);

        // The SHAPE of the credentials, never the credentials.
        //
        // Lengths and character class are enough to catch the mistake that
        // actually happens - Cloudflare shows a "Token value" above the two S3
        // keys, and pasting that instead produces a credential of the wrong
        // length that fails with a permissions error rather than a format one.
        // An access key id is 32 hex characters and a secret is 64.
        //
        // Logged only on failure, because there is no reason to print it when
        // everything works, and it is not something to leave lying in a log
        // that anyone with dashboard access can read.
        if (storageOptions.WantsObjectStorage)
        {
            static string Shape(string value) =>
                value.Length == 0 ? "empty"
                : value.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))
                    ? $"{value.Length} chars, lowercase hex"
                    : $"{value.Length} chars, NOT plain lowercase hex";

            app.Logger.LogError(
                "Storage credential shape - AccessKeyId: {KeyIdLength}; "
                + "SecretAccessKey: {SecretLength}; endpoint: {Endpoint}. "
                + "Expected 32 and 64 chars of lowercase hex.",
                Shape(storageOptions.AccessKeyId),
                Shape(storageOptions.SecretAccessKey),
                storageOptions.ServiceUrl);
        }
    }
}

app.MapControllers();

app.MapHealthChecks("/health", new HealthCheckOptions
{
    // Nothing tagged: liveness only. See the comment where these are registered.
    Predicate = _ => false
});

app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready")
});

// ---------------------------------------------------------------------------
// Where every unhandled exception ends up.
//
// The student is told nothing about what went wrong, which is correct - an
// exception message can name a table, a file path or a connection string. What
// they are given is a reference: eight characters they can quote in a bug
// report, printed in the log next to the stack trace it belongs to.
//
// Without that, finding the cause of one 500 means reading a server log by
// timestamp and hoping. With it, the log is searchable by the exact string the
// person who hit the error is looking at.
// ---------------------------------------------------------------------------
app.Map("/error", (HttpContext http, ILoggerFactory loggers) =>
{
    var failure = http.Features.Get<IExceptionHandlerPathFeature>();
    var reference = Guid.NewGuid().ToString("N")[..8];

    // Both ends of the chain, because which one carries the answer depends on
    // the library.
    //
    // Entity Framework wraps a useful PostgresException ("23503: violates
    // foreign key constraint...") inside a useless DbUpdateException ("An error
    // occurred while saving"), so the inner one is what you want. The AWS SDK
    // does the exact opposite: a clear AmazonS3Exception ("Access Denied")
    // wrapped around an HttpErrorResponseException whose entire message is
    // "Exception of type ... was thrown."
    //
    // Logging only the innermost, which this used to do, turned a diagnosis
    // into a guess for exactly that reason. Both are cheap; log both.
    var outer = failure?.Error;

    var cause = outer;
    while (cause?.InnerException is not null) cause = cause.InnerException;

    // Type and message go in the message template rather than being left to the
    // stack trace underneath. A log viewer's search filter matches single lines,
    // so anything on a following line is invisible the moment you search for
    // the reference - which is precisely when you are looking for it.
    loggers.CreateLogger("PursuitHQ.UnhandledError").LogError(
        outer,
        "Unhandled exception. Reference {Reference}. Path {Path}. "
        + "{ExceptionType}: {ExceptionMessage} | innermost {InnerType}: {InnerMessage}",
        reference,
        failure?.Path ?? "unknown",
        outer?.GetType().FullName ?? "unknown",
        outer?.Message ?? "no message",
        cause?.GetType().FullName ?? "unknown",
        cause?.Message ?? "no message");

    return Results.Json(
        new ApiErrorDto(
            "ServerError",
            $"Something went wrong. Please try again. (Reference {reference})"),
        statusCode: StatusCodes.Status500InternalServerError);
});

app.Run();
