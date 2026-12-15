using System;
using NUnit.Framework;
using Workwear.Domain.Operations;
using Workwear.Domain.Stock;
using Workwear.Domain.Stock.Documents;

namespace Workwear.Test.Domain.Stock.Documents {
	[TestFixture]
	public class ReturnEmployeeWearTest {
		[Test(Description = "Проверяет расчёт износа при возврате и списании выдачи сотруднику.")]
		[TestCase("2026-04-01", "2026-04-11", null, 100, "2026-05-01", 0, 0.20)]
		[TestCase("2026-04-01", "2026-04-11", null, 100, "2026-05-01", 0.90, 1.10)]
		[TestCase("2026-04-01", "2026-04-11", "2026-07-20", 100, "2026-04-06", 0.25, 0.25)]
		[TestCase("2026-04-01", null, "2026-07-10", 100, "2026-04-21", 0.25, 0.40)]
		[TestCase("2026-04-01", null, null, 100, "2026-04-21", 0.25, 0.45)]
		[TestCase("2026-04-01", null, null, null, "2026-04-21", 0.25, 0.25)]
		[TestCase("2026-09-01", "2026-12-01", "2027-03-11", 100, "2027-01-10", 0.25, 0.55)]
		[TestCase("2026-09-01", "2026-12-01", null, 100, "2027-01-20", 0.25, 0.75)]
		public void EmployeeReturnAndWriteoff(
			DateTime issuedOn, DateTime? startOfUse, DateTime? expiryByNorm, int? serviceLifeDays,
			DateTime documentDate, decimal initialWear, decimal expectedWear) {
			var issue = new EmployeeIssueOperation {
				Nomenclature = new Nomenclature { LifeDays = serviceLifeDays },
				OperationTime = issuedOn,
				StartOfUse = startOfUse,
				ExpiryByNorm = expiryByNorm,
				WearPercent = initialWear,
				Issued = 1
			};
			var returnDocument = new Return { Date = documentDate };
			var writeoff = new Writeoff { Date = documentDate };

			Assert.That(returnDocument.AddItem(issue, 1).WearPercent, Is.EqualTo(expectedWear), "Износ при возврате");
			Assert.That(writeoff.AddItem(issue, 1).WearPercent, Is.EqualTo(expectedWear), "Износ при списании");
		}
	}
}
