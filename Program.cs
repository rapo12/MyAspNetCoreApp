using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Mail;
using Microsoft.AspNetCore.HttpLogging;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddAuthentication();
builder.Services.AddAuthorization();
builder.Services.AddHttpLogging(options =>
{
    options.LoggingFields = HttpLoggingFields.All;
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/error");
}

app.UseHttpLogging();

app.Use(async (context, next) =>
{
    var stopwatch = Stopwatch.StartNew();

    await next(context);

    stopwatch.Stop();
    app.Logger.LogInformation("Request duration: {Duration} ms", stopwatch.ElapsedMilliseconds);
});

app.Use(async (context, next) =>
{
    var path = context.Request.Path;

    await next(context);

    app.Logger.LogInformation("Request path: {Path}; Response status: {StatusCode}",
        path, context.Response.StatusCode);
});

app.UseAuthentication();
app.UseAuthorization();

var users = new ConcurrentDictionary<int, User>();
users[1] = new User(1, "Alice Example", "alice@example.com");
users[2] = new User(2, "Bob Example", "bob@example.com");
var nextUserId = 2;

app.MapGet("/", () => "MyAspNetCoreApp User Management API");

app.MapGet("/users", () =>
    Results.Ok(users.Values.OrderBy(user => user.Id)));

app.MapGet("/users/{id:int}", (int id) =>
    users.TryGetValue(id, out var user)
        ? Results.Ok(user)
        : Results.NotFound(new { message = "User not found." }));

app.MapPost("/users", (UserRequest request) =>
{
    var validationErrors = Validate(request);
    if (validationErrors.Count > 0)
    {
        return Results.ValidationProblem(validationErrors);
    }

    var id = Interlocked.Increment(ref nextUserId);
    var user = new User(id, request.Name.Trim(), request.Email.Trim());
    users[id] = user;
    return Results.Created($"/users/{id}", user);
});

app.MapPut("/users/{id:int}", (int id, UserRequest request) =>
{
    if (!users.ContainsKey(id))
    {
        return Results.NotFound(new { message = "User not found." });
    }

    var validationErrors = Validate(request);
    if (validationErrors.Count > 0)
    {
        return Results.ValidationProblem(validationErrors);
    }

    var user = new User(id, request.Name.Trim(), request.Email.Trim());
    users[id] = user;
    return Results.Ok(user);
});

app.MapDelete("/users/{id:int}", (int id) =>
    users.TryRemove(id, out _)
        ? Results.NoContent()
        : Results.NotFound(new { message = "User not found." }));

app.MapGet("/throw", (HttpContext _) =>
    throw new InvalidOperationException("Test exception details"));

app.MapGet("/error", () =>
    Results.Problem("An unexpected error occurred.", statusCode: 500));

app.Run();

static Dictionary<string, string[]> Validate(UserRequest request)
{
    var errors = new Dictionary<string, string[]>();

    if (string.IsNullOrWhiteSpace(request.Name))
    {
        errors["name"] = ["Name is required."];
    }
    else if (request.Name.Trim().Length < 2 || request.Name.Trim().Length > 100)
    {
        errors["name"] = ["Name must contain between 2 and 100 characters."];
    }

    if (string.IsNullOrWhiteSpace(request.Email))
    {
        errors["email"] = ["Email is required."];
    }
    else
    {
        try
        {
            var address = new MailAddress(request.Email.Trim());
            if (!address.Address.Equals(request.Email.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                errors["email"] = ["Email format is invalid."];
            }
        }
        catch (FormatException)
        {
            errors["email"] = ["Email format is invalid."];
        }
    }

    return errors;
}

public record User(int Id, string Name, string Email);
public record UserRequest(string Name, string Email);
