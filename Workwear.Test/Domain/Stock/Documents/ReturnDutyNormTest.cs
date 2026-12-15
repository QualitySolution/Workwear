using System;
using NUnit.Framework;
using Workwear.Domain.Operations;
using Workwear.Domain.Stock;
using Workwear.Domain.Stock.Documents;

namespace Workwear.Test.Domain.Stock.Documents {
	[TestFixture]
	public class ReturnDutyNormTest {
		[Test(Description = "Проверяет расчёт износа при возврате, заодно и списании с дежурной нормы.")]
		[TestCase("2026-04-11", "2026-07-20", 100, 0.25, 0.40)]
		[TestCase("2026-04-11", "2026-07-20", null, 0, 0.20)]
		[TestCase("2026-04-11", null, 100, 0.25, 0.45)]
		[TestCase("2026-04-11", null, 100, 0.90, 1.10)]
		[TestCase("2026-04-11", null, null, 0.25, 0.25)]
		[TestCase(null, "2026-07-10", 100, 0.25, 0.25)]
		[TestCase(null, null, 100, 0.25, 0.55)]
		public void AddItem_CalculatesWearOnReturnAndWriteoffDate(
			DateTime? startOfUse, DateTime? expiryByNorm, int? serviceLifeDays, decimal initialWear, decimal expectedWear) {
			var issue = new DutyNormIssueOperation {
				Nomenclature = new Nomenclature { LifeDays = serviceLifeDays },
				OperationTime = new DateTime(2026, 4, 1),
				StartOfUse = startOfUse, 
				ExpiryByNorm = expiryByNorm,
				WearPercent = initialWear,
				Issued = 1
			};
			var documentDate = new DateTime(2026, 5, 1);
			var returnDocument = new Return { Date = documentDate };
			var writeoff = new Writeoff { Date = documentDate };

			Assert.That(returnDocument.AddItem(issue, 1).WearPercent, Is.EqualTo(expectedWear), "Износ при возврате");
			Assert.That(writeoff.AddItem(issue, 1).WearPercent, Is.EqualTo(expectedWear), "Износ при списании");
		}
	}
}
