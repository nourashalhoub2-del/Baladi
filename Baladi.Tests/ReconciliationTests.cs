using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.Services;
using Baladi.MunicipalityDesk.ViewModels;
using Baladi.SharedContracts.Enums;
using Baladi.SharedContracts.Finance;
using Microsoft.EntityFrameworkCore;

namespace Baladi.Tests;

public sealed class ReconciliationTests
{
    [Fact]
    public async Task Dashboard_includes_accepted_tax_receipts_once_and_keeps_currencies_separate()
    {
        await using var db = new MunicipalityDbContext(new DbContextOptionsBuilder<MunicipalityDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var charge = new TaxCharge { Id = Guid.NewGuid(), Amount = 25, Currency = "USD", Status = ChargeStatus.Paid };
        db.TaxCharges.Add(charge);
        db.TaxPayments.AddRange(
            new TaxPayment { Id = Guid.NewGuid(), ChargeId = charge.Id, Outcome = PaymentOutcome.Accepted },
            new TaxPayment { Id = Guid.NewGuid(), ChargeId = charge.Id, Outcome = PaymentOutcome.Rejected });
        db.Payments.AddRange(
            new MunicipalPayment { PaymentId = Guid.NewGuid(), Amount = 200000, Currency = "LBP", Status = "Paid", Category = "municipal-fee" },
            new MunicipalPayment { PaymentId = Guid.NewGuid(), Amount = 99, Currency = "USD", Status = "Declined", Category = "municipal-fee" });
        await db.SaveChangesAsync();
        var model = await new DashboardService(db).GetDashboardAsync(new DashboardFilterViewModel());
        Assert.Equal(2, model.SuccessfulPayments);
        Assert.Equal(25, Assert.Single(model.RevenueByCategory, x => x.Category == "municipal-tax" && x.Currency == "USD").Amount);
        Assert.Equal(200000, Assert.Single(model.RevenueByCategory, x => x.Currency == "LBP").Amount);
        Assert.Equal(2, model.RevenueByCategory.Count);
    }

    [Fact]
    public void Dashboard_priority_respects_staff_assignment_instead_of_report_age()
    {
        var item = new MunicipalCase
        {
            ReportId = Guid.NewGuid(), CaseNumber = "BAL-TEST", Category = "Pothole", Department = "Roads",
            Description = "Test", Location = "Test street", Priority = CasePriority.Low,
            CreatedAtUtc = DateTimeOffset.UtcNow.AddDays(-10)
        };
        Assert.Equal("Low", CasePresentationHelper.PriorityLabel(item));
        item.Priority = CasePriority.Urgent;
        Assert.True(CasePresentationHelper.IsUrgent(item));
    }
}
