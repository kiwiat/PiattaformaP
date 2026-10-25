using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace PiattaformaP.Dati.Migrations
{
    /// <inheritdoc />
    public partial class Iniziale : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Categorie",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Nome = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    Icona = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Colore = table.Column<string>(type: "TEXT", maxLength: 9, nullable: false),
                    Ordine = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Categorie", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "BolletteFisse",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CategoriaId = table.Column<int>(type: "INTEGER", nullable: false),
                    Fornitore = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    ImportoStimato = table.Column<long>(type: "INTEGER", nullable: false),
                    Frequenza = table.Column<int>(type: "INTEGER", nullable: false),
                    PrimaScadenza = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    NumeroScadenze = table.Column<int>(type: "INTEGER", nullable: true),
                    DataFine = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    Domiciliata = table.Column<bool>(type: "INTEGER", nullable: false),
                    Note = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    OccorrenzeGenerate = table.Column<int>(type: "INTEGER", nullable: false),
                    Attiva = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BolletteFisse", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BolletteFisse_Categorie_CategoriaId",
                        column: x => x.CategoriaId,
                        principalTable: "Categorie",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Bollette",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CategoriaId = table.Column<int>(type: "INTEGER", nullable: false),
                    Fornitore = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    Periodo = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    Importo = table.Column<long>(type: "INTEGER", nullable: false),
                    ImportoStimato = table.Column<bool>(type: "INTEGER", nullable: false),
                    Scadenza = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    DataPagamento = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    Metodo = table.Column<int>(type: "INTEGER", nullable: true),
                    Note = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    BollettaFissaId = table.Column<int>(type: "INTEGER", nullable: true),
                    Occorrenza = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Bollette", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Bollette_BolletteFisse_BollettaFissaId",
                        column: x => x.BollettaFissaId,
                        principalTable: "BolletteFisse",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Bollette_Categorie_CategoriaId",
                        column: x => x.CategoriaId,
                        principalTable: "Categorie",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Allegati",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    BollettaId = table.Column<int>(type: "INTEGER", nullable: false),
                    NomeOriginale = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                    NomeFile = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                    ContentType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Dimensione = table.Column<long>(type: "INTEGER", nullable: false),
                    CaricatoIl = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Allegati", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Allegati_Bollette_BollettaId",
                        column: x => x.BollettaId,
                        principalTable: "Bollette",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "Categorie",
                columns: new[] { "Id", "Colore", "Icona", "Nome", "Ordine" },
                values: new object[,]
                {
                    { 1, "#F59E0B", "💡", "Luce", 1 },
                    { 2, "#EF4444", "🔥", "Gas", 2 },
                    { 3, "#0EA5E9", "💧", "Acqua", 3 },
                    { 4, "#8B5CF6", "📞", "Telefono e Internet", 4 },
                    { 5, "#16A34A", "🗑️", "Rifiuti (TARI)", 5 },
                    { 6, "#64748B", "🏢", "Condominio", 6 },
                    { 7, "#0F766E", "🛡️", "Assicurazioni", 7 },
                    { 8, "#2563EB", "🚗", "Auto e bollo", 8 },
                    { 9, "#B45309", "🏛️", "Tasse e tributi", 9 },
                    { 10, "#6B7280", "📄", "Altro", 99 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Allegati_BollettaId",
                table: "Allegati",
                column: "BollettaId");

            migrationBuilder.CreateIndex(
                name: "IX_Bollette_BollettaFissaId_Occorrenza",
                table: "Bollette",
                columns: new[] { "BollettaFissaId", "Occorrenza" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Bollette_CategoriaId",
                table: "Bollette",
                column: "CategoriaId");

            migrationBuilder.CreateIndex(
                name: "IX_Bollette_DataPagamento",
                table: "Bollette",
                column: "DataPagamento");

            migrationBuilder.CreateIndex(
                name: "IX_Bollette_Scadenza",
                table: "Bollette",
                column: "Scadenza");

            migrationBuilder.CreateIndex(
                name: "IX_BolletteFisse_CategoriaId",
                table: "BolletteFisse",
                column: "CategoriaId");

            migrationBuilder.CreateIndex(
                name: "IX_Categorie_Nome",
                table: "Categorie",
                column: "Nome",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Allegati");

            migrationBuilder.DropTable(
                name: "Bollette");

            migrationBuilder.DropTable(
                name: "BolletteFisse");

            migrationBuilder.DropTable(
                name: "Categorie");
        }
    }
}
