# CraftStarter

Run with the .NET 11 SDK using `dotnet run` or press F5 in Visual Studio with ASP.NET and web development installed. Open the localhost URL printed in the console. Change the development port in Properties/launchSettings.json if it is already taken.

## Make it yours

1. Set the brand and navigation in MainLayout.razor. Edit the colours in wwwroot/brand.css and layout rules in wwwroot/starter.css.
2. Start at Pages/Home.razor. Add a Razor component with an @page directive under Pages, then link to it from MainLayout.razor.
3. Edit UI/StarterForm.razor and UI/StarterList.razor to change the input and grid. UI/RequestBoard.cs holds invented sample records. The board lives in the interactive layout and resets on reload.
4. Keep CraftPackages under source control while using the bundled preview. It supplies Craft @@VERSION@@ for this project. Other dependencies restore from your configured NuGet sources. To upgrade, replace all five Craft packages together and update the version in the project file. The feed is excluded from publishing.

## Before deployment

Add authentication, authorization, persistent storage, server validation and HTTPS appropriate for your hosting environment. The local profile is HTTP on localhost. This starter includes no accounts, secrets, external database or telemetry. Publish with `dotnet publish -c Release`. Interactive Server requires a persistent browser connection. Review LICENSE.txt before distributing Craft.
