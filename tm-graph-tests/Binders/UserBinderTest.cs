using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using tm_graph.Types;
using tm_graph_src;
using tm_graph_src.Binders;
using tm_graph_src.Exceptions;
using tm_graph_src.Options;

namespace tm_graph_tests.Binders;

public sealed class UserBinderTest : IDisposable
{
    private static readonly ParameterInfo NoTrackParameter = GetParameter(nameof(NoTrackAction));
    private static readonly ParameterInfo TrackParameter = GetParameter(nameof(TrackAction));
    private static readonly ParameterInfo UnattributedParameter = GetParameter(nameof(UnattributedAction));

    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly ServiceProvider _services;
    private readonly ModelMetadataProvider _metadataProvider;

    public UserBinderTest()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
        using (var context = new AppDbContext(_options))
        {
            context.Database.EnsureCreated();
        }

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMvcCore();
        _services = services.BuildServiceProvider();
        _metadataProvider = (ModelMetadataProvider)_services.GetRequiredService<IModelMetadataProvider>();
    }

    public void Dispose()
    {
        _services.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task Bind_NoTrack_ReturnsDetachedUserAndDoesNotPersistChanges()
    {
        Seed();
        using var context = new AppDbContext(_options);
        var sessionUser = LoadSessionUser(context);

        var bound = await BindAsync(context, NoTrackParameter, sessionUser);

        Assert.Same(sessionUser, bound);
        Assert.Equal(EntityState.Detached, context.Entry(bound).State);

        bound.Username = "changed";
        await context.SaveChangesAsync();

        using var verify = new AppDbContext(_options);
        Assert.Equal("oldname", (await verify.Users.SingleAsync()).Username);
    }

    [Fact]
    public async Task Bind_Track_AttachesUserAsUnchangedAndPersistsChanges()
    {
        Seed();
        using var context = new AppDbContext(_options);
        var sessionUser = LoadSessionUser(context);

        var bound = await BindAsync(context, TrackParameter, sessionUser);

        Assert.Same(sessionUser, bound);
        Assert.Equal(EntityState.Unchanged, context.Entry(bound).State);

        bound.Username = "newname";
        await context.SaveChangesAsync();

        using var verify = new AppDbContext(_options);
        var stored = await verify.Users.SingleAsync();
        Assert.Equal("newname", stored.Username);
        Assert.Equal("old@example.com", stored.Email);
        Assert.Equal("hash", stored.Hash);
    }

    [Fact]
    public async Task Bind_NoTrack_ResetsAlreadyTrackedChanges()
    {
        Seed();
        using var context = new AppDbContext(_options);
        var tracked = await context.Users.SingleAsync();
        tracked.Username = "dirty";

        var bound = await BindAsync(context, NoTrackParameter, tracked);

        Assert.Equal(EntityState.Detached, context.Entry(bound).State);
        await context.SaveChangesAsync();

        using var verify = new AppDbContext(_options);
        Assert.Equal("oldname", (await verify.Users.SingleAsync()).Username);
    }

    [Fact]
    public async Task Bind_WithoutSessionUser_ThrowsInternalServerError()
    {
        using var context = new AppDbContext(_options);

        await Assert.ThrowsAsync<InternalServerErrorException>(
            () => BindAsync(context, NoTrackParameter, sessionUser: null));
    }

    [Fact]
    public async Task Bind_WithoutCurrentUserAttribute_Throws()
    {
        Seed();
        using var context = new AppDbContext(_options);
        var sessionUser = LoadSessionUser(context);

        // TODO: binder currently fails with NullReferenceException; expected to be a descriptive exception.
        await Assert.ThrowsAsync<NullReferenceException>(
            () => BindAsync(context, UnattributedParameter, sessionUser));
    }

    private static ParameterInfo GetParameter(string methodName) =>
        typeof(UserBinderTest)
            .GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetParameters()[0];

    private Task NoTrackAction([CurrentUser] User user) => Task.CompletedTask;

    private Task TrackAction([CurrentUser(TrackingMode.Track)] User user) => Task.CompletedTask;

    private Task UnattributedAction(User user) => Task.CompletedTask;

    private void Seed()
    {
        using var context = new AppDbContext(_options);
        var user = new User
        {
            Username = "oldname",
            Email = "old@example.com",
            Hash = "hash"
        };
        context.Users.Add(user);
        context.Sessions.Add(new Session
        {
            UserId = user.Id,
            User = user,
            UserAgent = "test-agent",
            TokenHash = "token-hash",
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(1)
        });
        context.SaveChanges();
    }

    private static User LoadSessionUser(AppDbContext context) =>
        context.Sessions.Include(s => s.User).AsNoTracking().Single().User;

    private async Task<User> BindAsync(AppDbContext context, ParameterInfo parameter, User? sessionUser)
    {
        var httpContext = new DefaultHttpContext();
        if (sessionUser is not null)
        {
            httpContext.Items[SessionAuthenticationOptions.ContextItemUserKey] = sessionUser;
        }

        var bindingContext = new DefaultModelBindingContext
        {
            ActionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor()),
            ModelMetadata = _metadataProvider.GetMetadataForParameter(parameter),
            ModelName = parameter.Name!,
            ModelState = new ModelStateDictionary()
        };

        await new UserBinder(context).BindModelAsync(bindingContext);

        return Assert.IsType<User>(bindingContext.Result.Model);
    }
}
