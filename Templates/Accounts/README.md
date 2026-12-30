# CraftStarter accounts

Run the UI with `dotnet run` from this directory or use the solution's AppHost if present. Use the HTTPS address and a trusted development certificate (`dotnet dev-certs https --trust`). Register with a unique test address and a password of 12–100 characters including upper and lower case, a number and a symbol.

In Development the app migrates SQLite at startup. Open the newest **App_Data/mail** HTML file locally to confirm the address. Password reset and email changes use the same pickup directory. Protect and delete these files after use. They contain single-use credentials. Never serve App_Data or check it in. Only use Development on a trusted machine.

Sign in and open **Workspace**. In Profile, enroll a passkey on a supported device or enter the setup key manually in an authenticator and save your recovery codes safely. Sessions rotates the Identity security stamp and renews this browser. Other cookies and active circuits revalidate within one minute. Logout affects the current browser.

## Before deployment

- Keep the matching CraftPackages feed for restore. Publish this UI separately. Set an exact public hostname in AllowedHosts for confirmation links and a valid HttpsPort (default 443). Terminate HTTPS at the app or configure trusted proxies and forwarded headers before redirection and rate limiting. Avoid logging URLs, tokens or personal data at proxies and in telemetry.
- Set ConnectionStrings__Accounts to a SQLite connection string pointing to a durable, access-controlled location. Create the parent directory first. Back up the database. Run the published assembly with `--migrate` once from the deployment directory before serving traffic. Development alone migrates automatically. Plan a different provider and migrations before scaling across hosts.
- Provide Email__Host, Email__SenderAddress and, if required, Email__UserName and Email__Password through secure deployment configuration. Craft.Emails uses STARTTLS on port 587 by default. Configure Email__Port and Email__Security for your provider. Verify real delivery and monitor failures. Users can request another confirmation if delivery fails.
- Persist and protect ASP.NET Core Data Protection keys. Isolate each application, review signup policy and account recovery, test backups and configure distributed abuse controls for multi-instance hosting. The built-in account POST limit is per IP per process. Enforce access policies again on sensitive operations.
- The UI uses static server rendering for Identity forms and Interactive Server elsewhere. Keep antiforgery protection on all new form submissions. The underlying .NET 11 Individual Accounts pages are generated into Components/Account. Review SDK security updates when upgrading.
