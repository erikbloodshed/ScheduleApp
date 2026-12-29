using AwesomeAssertions;
using Tinapayan.Shared.Core.Interfaces;

namespace Tinapayan.Shared.Core.Tests.Interfaces;

public sealed class BackupProofTests
{
    private static readonly DatabaseBackup Backup = new("C:/Backups/a.backup", "bakeshop", BackupKind.Manual, new DateTime(2026, 10, 3), 1);

    [Test]
    public void What_a_backup_holds_reads_as_a_sentence_says_it()
    {
        Holding(new("raw materials", 117), new("sub-recipes", 30), new("products", 1088)).Should().Be("117 raw materials, 30 sub-recipes and 1,088 products");
        Holding(new("customers", 2), new("sales orders", 0)).Should().Be("2 customers and 0 sales orders");
        Holding(new HeldCount("products", 5)).Should().Be("5 products");
        Holding().Should().BeEmpty();
    }

    private static string Holding(params HeldCount[] holds) => new BackupProof(Backup, 12, holds).HoldsText;
}
