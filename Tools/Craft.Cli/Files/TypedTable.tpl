        migrationBuilder.CreateTable("__Table__", table => new
        {
            Scope = table.Column<string>(maxLength: 100, nullable: false),
            Account = table.Column<string>(maxLength: 128, nullable: false),
            Id = table.Column<long>(nullable: false),
            Revision = table.Column<long>(nullable: false),
__Fields__
        }, constraints: table =>
        {
            table.PrimaryKey("PK___Table__", x => new { x.Scope, x.Account, x.Id });
__ForeignKey__
        });
