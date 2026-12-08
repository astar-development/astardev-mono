using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Web.Components.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

public sealed class ConnectionStatusShould : WebComponentContext
{
    [Fact]
    public void say_the_daemon_is_unreachable_until_it_connects()
    {
        var page = Render<ConnectionStatus>();

        page.Find("p.connection").ClassList.ShouldContain("connection-disconnected");
        page.Find("p.connection").TextContent.ShouldStartWith("The CloudSync daemon is not reachable.");
    }

    [Fact]
    public void follow_the_shared_connection_as_it_changes()
    {
        var page = Render<ConnectionStatus>();

        page.InvokeAsync(() => Services.GetRequiredService<ConnectionViewModel>().State = ConnectionState.Connected);

        page.WaitForAssertion(() => page.Find("p.connection").TextContent.ShouldBe("The CloudSync daemon is reachable."));
    }

    [Fact]
    public void speak_spanish_when_the_language_is_spanish()
    {
        UseLanguage("es-ES");

        var page = Render<ConnectionStatus>();

        page.Find("h1").TextContent.ShouldBe("Conexión con el daemon");
    }
}
