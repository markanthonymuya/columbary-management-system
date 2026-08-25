using Columbary.Application;
using Columbary.Domain;
using Columbary.Infrastructure;

var failures = new List<string>();

Check(NicheCode.IsValid("A07-4"), "Valid niche code was rejected.");
Check(NicheCode.IsValid("K01-1")&&NicheCode.IsValid("AA50-7"), "Managed block niche code was rejected.");
Check(NicheCode.IsValid("A50-7")&&NicheCode.Format('A',1,1)=="A01-1","Row-and-floor niche formatting failed.");
Check(NicheCode.Describe("B08-1")=="B08-1 (Lower A-8)"&&NicheCode.Describe("A01-7")=="A01-7 (Upper B-1)","Descriptive niche reference formatting failed.");
Check(NicheCode.DescribeLocation("A01-7",true)=="Sister Lucia Upper B-1 (A01-7)","Profile location formatting failed.");
Check(!NicheCode.IsValid("A51-1")&&!NicheCode.IsValid("A01-8")&&!NicheCode.IsValid("A1-01"),"Out-of-range or legacy niche coordinates were accepted.");
Check(DocumentNumber.Format(1) == "00001", "Five-digit document formatting failed.");
Check(DocumentNumber.Format(99_999) == "99999", "Upper five-digit formatting failed.");
Check(DocumentNumber.Format(100_000) == "100000", "Six-digit expansion failed.");
Check(DocumentNumber.Format(DocumentType.CashCheckVoucher,1) == "CV#00001", "Cash/check voucher prefix formatting failed.");
Check(DocumentNumber.Format(DocumentType.AcknowledgementReceipt,1) == "AR#00001", "Acknowledgment receipt prefix formatting failed.");
Check(DocumentNumber.Format(DocumentType.DepositVoucher,1) == "DEP#00001", "Deposit voucher prefix formatting failed.");
Check(DocumentNumber.Format(DocumentType.JournalVoucher,1) == "JV#00001", "Journal voucher prefix formatting failed.");
Check(DocumentNumber.IsValidPhysicalReceipt("00125"), "Valid physical receipt was rejected.");
Check(!DocumentNumber.IsValidPhysicalReceipt("125"), "Short physical receipt was accepted.");

var userId = Guid.NewGuid();
var nicheId = Guid.NewGuid();
var rate = new AnnualRate(Guid.NewGuid())
{
    CoverageYear = 2028,
    Amount = 3000m,
    AssessmentDate = new DateOnly(2028, 1, 1),
    DueDate = new DateOnly(2028, 3, 31),
    CreatedByUserId = userId
};
var advance = new AdvanceAllocation(Guid.NewGuid())
{
    PaymentTransactionId = Guid.NewGuid(),
    NicheId = nicheId,
    CoverageYear = 2028,
    Amount = 2000m,
    AcceptedProtectedRate = 2000m,
    IsFullyProtected = true,
    CreatedByUserId = userId
};
var assessment = new AnnualMaintenanceService().Calculate(nicheId, rate, advance, userId);
Check(assessment.AssessedAmount == 2000m, "Protected advance rate was not honored.");
Check(assessment.Balance == 0m, "Fully protected advance produced a balance.");

var databasePath = Path.Combine(Path.GetTempPath(), $"columbary-smoke-{Guid.NewGuid():N}.db");
try
{
    var initializer = new DatabaseInitializer(databasePath);
    await initializer.InitializeAsync();
    try { await new AccountingService(databasePath).EnsureReadyAsync(); }
    catch (Exception exception) { failures.Add($"Accounting startup migration failed: {exception.Message}"); }
    var sequences = new SqliteDocumentSequenceRepository(databasePath);
    Check(await sequences.PeekNextAsync(DocumentType.AcknowledgementReceipt) == 1,
        "SQLite document sequence did not initialize at 00001.");
    await sequences.ReserveAsync(DocumentType.AcknowledgementReceipt, 126);
    Check(await sequences.PeekNextAsync(DocumentType.AcknowledgementReceipt) == 126,
        "SQLite document sequence reservation failed.");

    var developmentUser = new AuthenticatedUser(userId, "smoke-google-subject", "smoke@example.local",
        "Smoke Administrator", UserRole.Administrator);
    var records = new CoreRecordsService(databasePath);
    await records.EnsureFirstRunAsync(developmentUser);
    var userAccounts=new LocalUserAccountService(databasePath);
    await userAccounts.EnsureReadyAsync();
    var initialAdmin=await userAccounts.SignInAsync("admin","Admin@12345");
    Check(initialAdmin is not null&&initialAdmin.MustChangePassword&&initialAdmin.User.Role==UserRole.Administrator,
        "Initial local administrator login or forced password change was not configured.");
    await userAccounts.ChangeOwnPasswordAsync(initialAdmin!.User.UserId,"SecureAdmin9");
    Check((await userAccounts.SignInAsync("admin","SecureAdmin9"))?.MustChangePassword==false,
        "Administrator password change did not take effect.");
    await userAccounts.CreateUserAsync("secretary1","Test Secretary","secretary@example.test",UserRole.Secretary,true,"Secretary9A",initialAdmin.User);
    var secretaryLogin=await userAccounts.SignInAsync("secretary1","Secretary9A");
    Check(secretaryLogin is not null&&secretaryLogin.User.Role==UserRole.Secretary&&secretaryLogin.MustChangePassword,
        "Administrator-created Secretary could not sign in with the temporary password.");
    var managedUsers=await userAccounts.GetUsersAsync(initialAdmin.User);
    Check(managedUsers.Count==2&&managedUsers.Any(x=>x.Username=="secretary1"),"User register omitted the created account.");
    var managedSecretary=managedUsers.Single(x=>x.Username=="secretary1");
    await userAccounts.UpdateUserAsync(managedSecretary.Id,managedSecretary.DisplayName,managedSecretary.Email,UserRole.Secretary,true,false,initialAdmin.User);
    Check((await userAccounts.SignInAsync("secretary1","Secretary9A"))?.User.CanEditTransactions==false,"Administrator could not disable Secretary transaction editing.");
    await userAccounts.UpdateUserAsync(managedSecretary.Id,managedSecretary.DisplayName,managedSecretary.Email,UserRole.Secretary,true,true,initialAdmin.User);
    try{await userAccounts.UpdateUserAsync(initialAdmin.User.UserId,initialAdmin.User.DisplayName,initialAdmin.User.Email,UserRole.Secretary,true,true,initialAdmin.User);failures.Add("The final active administrator was allowed to demote their own account.");}
    catch(InvalidOperationException) { }
    var organization=await records.GetOrganizationAsync();
    Check(organization.Name=="Diocesan Shrine and Parish of Our Lady of Fatima",
        "Default organization name was not initialized.");
    await records.UpdateOrganizationAsync(organization.Name,"Fatima Parish Address","(02) 1234-5678",developmentUser);
    organization=await records.GetOrganizationAsync();
    Check(organization.Address=="Fatima Parish Address"&&organization.PhoneNumber=="(02) 1234-5678",
        "Administrator organization update failed.");
    var vouchers=new VoucherService(databasePath);
    var expenseCodes=await vouchers.GetVoucherAccountCodesAsync();
    Check(expenseCodes.Any(x=>x.Name=="Salaries and Wages")&&expenseCodes.Any(x=>x.Code=="5210"&&x.Name=="Telephone and Communications Expense")
        &&expenseCodes.Any(x=>x.Code=="1300"&&x.Name=="Merchandise Inventory")&&expenseCodes.Any(x=>x.Code=="2000"&&x.AccountType=="PayrollPayable")
        &&expenseCodes.Any(x=>x.Code=="1010")&&expenseCodes.All(x=>x.AccountType is "Expense" or "PayrollPayable" or "CostRecoverable"||x.Code=="1010"),"Cash/check voucher expense, petty-cash replenishment, cost-recovery, and payroll payable codes were incomplete or unfiltered.");
    var depositNumber=await vouchers.SaveDepositAsync("00001",new DateOnly(2026,7,19),"Cash and checks","Parish bank","DEP-TEST",1500m,"Test deposit",developmentUser);
    var cashVoucherNumber=await vouchers.SaveCashVoucherAsync("00001",new DateOnly(2026,7,19),"Test Supplier","5100","Office supplies",null,null,750m,developmentUser);
    Check(depositNumber=="00001"&&cashVoucherNumber=="00001","Voucher document sequences did not begin independently at five digits.");
    Check((await vouchers.GetDepositsAsync()).Count==1&&(await vouchers.GetCashVouchersAsync()).Count==1,"Saved vouchers did not appear in their registers.");
    await vouchers.SaveCashVoucherAsync("00002",new DateOnly(2026,7,20),"Different Payee","5200","Building repair",null,null,900m,developmentUser);
    await vouchers.SaveCashVoucherAsync("00003",new DateOnly(2026,7,19),"Test Employee","5110","Salary deductions including healthcare benefit payable","CHK-003","Operating Account",1000m,developmentUser,"1500",200m,100m,50m,50m,25m);
    await vouchers.SaveCashVoucherAsync("00004",new DateOnly(2026,7,20),"Social Security System","2110","Remittance of SSS contributions","CHK-004","Operating Account",100m,developmentUser);
    var pettyNumber=await vouchers.SavePettyCashVoucherAsync("PCV#00001",new DateOnly(2026,7,20),"Local Supplier","5100","Small office purchase",125m,developmentUser);
    Check(pettyNumber=="PCV#00001","Petty cash voucher number was not retained.");
    Check((await vouchers.GetPettyCashVouchersAsync(new DateOnly(2026,7,20),new DateOnly(2026,7,20))).Count==1,"Petty cash register did not contain the saved voucher.");
    Check((await vouchers.GetPettyCashBalanceAsync(new DateOnly(2026,7,20),new DateOnly(2026,7,20))).PeriodDisbursements==125m,"Petty cash period disbursements were calculated incorrectly.");
    var pettySaved=(await vouchers.GetPettyCashVouchersAsync(new DateOnly(2026,7,20),new DateOnly(2026,7,20))).Single();
    await vouchers.UpdatePettyCashVoucherAsync(new(pettySaved.Id,pettySaved.DocumentNumber,pettySaved.Date,pettySaved.Payee,pettySaved.AccountCode,"Corrected small office purchase",130m),developmentUser);
    Check((await vouchers.GetPettyCashBalanceAsync(new DateOnly(2026,7,20),new DateOnly(2026,7,20))).PeriodDisbursements==130m,"Edited petty cash amount did not update its register and balance.");
    var imprestBeforeReplenishment=await vouchers.GetPettyCashImprestMonitorAsync();
    Check(imprestBeforeReplenishment.UnreplenishedAmount==130m&&imprestBeforeReplenishment.UnreplenishedVouchers.Single().Id==pettySaved.Id,
        "Petty Cash imprest monitor did not identify the unreplenished PCV.");
    var searchedVouchers=await vouchers.GetCashVouchersAsync(new DateOnly(2026,7,19),new DateOnly(2026,7,20),"Office supplies");
    Check(searchedVouchers.Count==1&&searchedVouchers[0].Payee=="Test Supplier","Cash/check voucher search by particulars failed.");
    Check((await vouchers.GetDepositsAsync(new DateOnly(2026,7,20),new DateOnly(2026,7,20))).Count==0,"Deposit register date filtering failed.");
    var reports=new ReportService(databasePath);
    var cashPosition=await reports.GenerateAsync("Cash Position Report",new DateOnly(2026,7,19),new DateOnly(2026,7,20));
    Check(cashPosition.Rows.Count==3&&cashPosition.Rows.Any(x=>x.Column1=="Cash-on-Hand")&&cashPosition.Rows.Any(x=>x.Column1=="Petty Cash")&&cashPosition.Rows.Any(x=>x.Column1=="Cash-in-Bank"),"Cash position report did not summarize all configured cash accounts.");
    var disbursementReport=await reports.GenerateAsync("Statement of Receipts and Disbursements",new DateOnly(2026,7,19),new DateOnly(2026,7,20));
    Check(disbursementReport.Rows.Any(x=>x.Column1=="Disbursement"&&x.Column2=="5100"),"Receipts and disbursements statement omitted an expense-account subtotal.");
    Check(disbursementReport.Rows.All(x=>x.Column1!="Disbursement"||x.Column2!="1010")&&disbursementReport.Rows.Single(x=>x.Column1=="Disbursement"&&x.Column2=="5100").Column5.Contains("750.00"),"Statement included Petty Cash replenishment or an unreplenished PCV instead of Check-Voucher-paid expenses only.");
    Check(await vouchers.SuggestDocumentNumberAsync(true)=="CV#00005","Pre-printed cash/check voucher suggestion did not advance from the actual number.");
    Check(MoneyInWords.PhilippinePeso(1250.75m)=="One Thousand Two Hundred Fifty Pesos and Seventy Five Centavos Only","Amount-in-words conversion failed.");
    Check(MoneyInWords.PhilippinePesoWithFraction(1250.50m)=="One Thousand Two Hundred Fifty Pesos & 50/100 Only","Check fraction amount-in-words conversion failed.");
    try{await records.UpdateOrganizationAsync("Unauthorized Name",null,null,developmentUser with{Role=UserRole.Secretary});failures.Add("Secretary was allowed to edit organization information.");}
    catch(UnauthorizedAccessException) { }
    var initialDashboard = await records.GetDashboardAsync();
    Check(initialDashboard.TotalAssignable == 3500, "First-run setup did not generate 3,500 niches.");
    Check(initialDashboard.Available == 3500, "New niches were not initialized as available.");
    var blockANiches=await records.GetNichesAsync("A");
    Check(blockANiches.Count==350&&blockANiches.Any(x=>x.NicheCode=="A01-1"&&x.Level==1&&x.Position==1)&&blockANiches.Any(x=>x.NicheCode=="A50-7"&&x.Level==7&&x.Position==50),"Named-row and floor-level niche inventory was not generated correctly.");
    await records.CreateBlockAsync(new("K","New Memorial Block"),developmentUser);
    Check((await records.GetBlocksAsync()).Any(x=>x.Code=="K"&&x.Name=="New Memorial Block"),"Administrator-created block was not listed.");
    await records.CreateNicheAsync(new("K",1,1,4),developmentUser);
    Check((await records.GetNichesAsync("K")).Single().NicheCode=="K01-1","Administrator-created niche was not added to its block.");
    try{await records.CreateNicheAsync(new("K",2,1,4),developmentUser with{Role=UserRole.Secretary});failures.Add("Secretary was allowed to create a niche.");}catch(UnauthorizedAccessException){}
    await records.DeleteNicheAsync("K01-1",developmentUser);
    await records.DeleteBlockAsync("K",developmentUser);
    Check(!(await records.GetBlocksAsync()).Any(x=>x.Code=="K"),"Empty administrator-created block was not deleted.");

    await records.CreateCustomerAndAssignAsync(new NewCustomerRequest(
        "Test Donor", "09170000000", "donor@example.test", "Test Address", "A07-4",
        new DateOnly(2026, 7, 19), "Workflow test"), developmentUser);
    var customers = await records.SearchCustomersAsync("Test Donor");
    Check(customers.Count == 1 && customers[0].NicheCode == "A07-4",
        "Customer registration or niche assignment failed.");
    var profile = await records.GetNicheProfileAsync("A07-4");
    Check(profile.CustomerName == "Test Donor" && profile.Email == "donor@example.test",
        "Assigned niche did not return the donor profile.");
    try{await records.DeleteNicheAsync("A07-4",developmentUser);failures.Add("A niche with a donor assignment was permanently deleted.");}catch(InvalidOperationException){}
    await records.CreateCustomerAndAssignAsync(new NewCustomerRequest(
        "Mistaken Assignment Donor", null, null, null, "A08-4",
        new DateOnly(2026, 7, 19), "Removal workflow test"), developmentUser);
    try
    {
        await records.RemoveNicheAssignmentAsync("A08-4", "Unauthorized removal", developmentUser with { Role=UserRole.Secretary });
        failures.Add("Secretary was allowed to remove a niche assignment.");
    }
    catch (UnauthorizedAccessException) { }
    await records.RemoveNicheAssignmentAsync("A08-4", "Donor was assigned to the wrong niche during encoding.", developmentUser);
    var releasedNiche=(await records.GetNichesAsync("A")).Single(x=>x.NicheCode=="A08-4");
    Check(releasedNiche.Status==NicheStatus.Available&&releasedNiche.CustomerName is null,
        "Removing an erroneous assignment did not return the niche to Available.");
    Check((await records.SearchCustomersAsync("Mistaken Assignment Donor")).Single().NicheCode is null,
        "The donor profile was not retained as unassigned after correcting the niche assignment.");

    var financial = new FinancialService(databasePath);
    var combinedReceiptCodes = await financial.GetAccountCodesAsync(TransactionKind.Payment);
    Check(combinedReceiptCodes.Any(x => x.AccountType == "Receivable") &&
          combinedReceiptCodes.Any(x => x.AccountType == "Donation") &&
          new[]{"4100","4200","4900"}.All(code=>combinedReceiptCodes.Any(x=>x.Code==code)) &&
          new[]{"4190","4210","4220","4230","4240","4250","4290"}.All(code=>combinedReceiptCodes.All(x=>x.Code!=code)),
        "Combined payment/donation entry did not enforce the restructured three-account 4xxx chart.");
    Check(await financial.SuggestNextReceiptNumberAsync() == "AR#00126",
        "Suggested receipt did not follow the reserved continuing sequence.");
    await financial.PostAsync(new PostAccountTransactionRequest("A07-4", TransactionKind.Charge,
        new DateOnly(2026, 7, 19), "1100", 1000m, null, "Niche acquisition charge"), developmentUser);
    var paymentId = await financial.PostAsync(new PostAccountTransactionRequest("A07-4", TransactionKind.Payment,
        new DateOnly(2026, 7, 19), "1100", 400m, "00126", "Partial payment"), developmentUser);
    var donationId = await financial.PostAsync(new PostAccountTransactionRequest("A07-4", TransactionKind.Donation,
        new DateOnly(2026, 7, 19), "4100", 200m, "00127", "General donation"), developmentUser);
    var account = await financial.GetAccountAsync("A07-4");
    Check(account.Charges == 1000m && account.PaymentsAndCredits == 400m &&
          account.Donations == 200m && account.Balance == 600m,
        "Account totals or outstanding balance were calculated incorrectly.");
    Check(await financial.SuggestInvoiceNumberAsync()=="INV#00001","Invoice numbering did not begin with INV#00001.");
    var invoice=await financial.CreateInvoiceAsync("A07-4",new DateOnly(2026,7,19),new DateOnly(2026,8,18),account.OpenReceivables!.Select(x=>x.AccountCode).ToList(),developmentUser);
    Check(invoice.InvoiceNumber=="INV#00001"&&invoice.DueDate==new DateOnly(2026,8,18)&&invoice.Total==600m&&invoice.Lines.Count==1&&invoice.Lines[0].Description.Contains("Niche acquisition charge",StringComparison.OrdinalIgnoreCase),"Consolidated invoice did not retain its number, due date, charge particulars, and outstanding total.");
    Check(await financial.SuggestInvoiceNumberAsync()=="INV#00002","Invoice sequence did not advance after issuance.");
    Check((await financial.GetInvoicesAsync("A07-4")).Single().Status=="Issued","Issued invoice was not available in the invoice manager.");
    try{await financial.DeleteInvoiceAsync(invoice.Id,"",developmentUser);failures.Add("Invoice deletion was accepted without a reason.");}catch(InvalidOperationException){}
    await financial.DeleteInvoiceAsync(invoice.Id,"Consolidated invoice prepared in error",developmentUser with{Role=UserRole.Secretary});
    Check((await financial.GetInvoicesAsync("A07-4")).Count==0,"Deleted invoice remained visible in the donor invoice list.");
    await financial.PostAsync(new PostAccountTransactionRequest("A07-4",TransactionKind.Charge,new DateOnly(1900,1,1),"1100",1000m,null,"Historical niche acquisition record"),developmentUser);
    Check(await financial.NeedsAcquisitionVerificationAsync("A07-4"),"Historical acquisition record was not marked for verification.");
    await financial.VerifyAcquisitionPaymentAsync("A07-4",new(1000m,1000m,new DateOnly(2018,1,1),"Verified filed receipt"),developmentUser with{Role=UserRole.Secretary});
    Check(!await financial.NeedsAcquisitionVerificationAsync("A07-4"),"Verified acquisition continued to appear as subject to verification.");
    Check(await financial.SuggestNextReceiptNumberAsync() == "AR#00128",
        "Receipt sequence did not advance from the actual physical receipt.");
    try
    {
        await financial.PostAsync(new PostAccountTransactionRequest("A07-4", TransactionKind.Payment,
            new DateOnly(2026, 7, 19), "1100", 50m, "00127", "Duplicate"), developmentUser);
        failures.Add("Duplicate physical receipt number was accepted.");
    }
    catch (InvalidOperationException) { }
    var itemizedReceiptIds=await financial.PostItemizedReceiptAsync("A07-4",new DateOnly(2034,2,10),"00888",
        [new(null,"4200","Annual Maintenance Fee Income","Annual maintenance 2026",600m),new(null,"4900","Other Receipts and Donations","Parish donation",250m)],developmentUser);
    Check(itemizedReceiptIds.Count==2,"The itemized receipt did not create every accounting allocation.");
    var receiptBreakdownLines=await financial.GetReceiptBreakdownAsync(itemizedReceiptIds[0]);
    Check(receiptBreakdownLines.Count==2&&receiptBreakdownLines.Sum(x=>x.Amount)==850m,"The saved receipt breakdown or total was incorrect.");
    var editedReceiptIds=await financial.UpdateItemizedReceiptAsync(itemizedReceiptIds[0],new DateOnly(2034,2,10),"00888",
        [new(null,"4100","Niche Sale Income","Niche acquisition payment",500m),new(null,"4900","Other Receipts and Donations","Parish donation",350m)],developmentUser);
    receiptBreakdownLines=await financial.GetReceiptBreakdownAsync(editedReceiptIds[0]);
    Check(receiptBreakdownLines.Count==2&&receiptBreakdownLines.Any(x=>x.AccountCode=="4100"&&x.Amount==500m)&&receiptBreakdownLines.Sum(x=>x.Amount)==850m,
        "Administrator itemized receipt editing did not replace all account allocations.");
    var secretary = developmentUser with { Role = UserRole.Secretary };
    var cancellableId=await financial.PostAsync(new PostAccountTransactionRequest("A07-4",TransactionKind.Charge,new DateOnly(2026,7,19),"1100",50m,null,"Charge entered in error"),developmentUser);
    await financial.DeleteTransactionAsync(cancellableId,"Same-day secretary correction",secretary);
    account=await financial.GetAccountAsync("A07-4");
    Check(account.Balance==600m&&account.Transactions.Any(x=>x.Id==cancellableId&&x.IsReversed),"Same-day secretary transaction deletion did not cancel its financial effect while preserving history.");
    await financial.UpdateDonationDateAsync(donationId,new DateOnly(2026,7,18),secretary);
    account=await financial.GetAccountAsync("A07-4");
    Check(account.Transactions.Any(x=>x.Id==donationId&&x.Date==new DateOnly(2026,7,18)),
        "Secretary donation date correction was not saved.");
    await financial.UpdateDonationDateAsync(donationId,new DateOnly(2026,7,19),developmentUser);
    try{await financial.UpdateDonationDateAsync(paymentId,new DateOnly(2026,7,18),secretary);failures.Add("A non-donation transaction date was editable through donation date correction.");}catch(InvalidOperationException){}
    await financial.UpdateTransactionAsync(new(paymentId,new DateOnly(2026,7,19),"1100",400m,"00126","Secretary corrected payment description"),secretary);
    account=await financial.GetAccountAsync("A07-4");
    Check(account.Transactions.Any(x=>x.Id==paymentId&&x.Description=="Secretary corrected payment description"),
        "Secretary could not edit a recorded donor transaction.");
    await financial.UpdateTransactionAsync(new(paymentId,new DateOnly(2026,7,19),"1100",400m,"00126","Same-day secretary edit"),secretary with{CanEditTransactions=false});
    await financial.UpdateTransactionAsync(new(paymentId,new DateOnly(2026,7,19),"4200",400m,"00126","Annual maintenance paid on time"),secretary);
    account=await financial.GetAccountAsync("A07-4");
    Check(account.Transactions.Any(x=>x.Id==paymentId&&x.Kind==TransactionKind.Donation&&x.AccountCode=="4200"),
        "A recorded receipt could not be reclassified from a receivable payment to direct annual-maintenance income.");
    await financial.UpdateTransactionAsync(new(paymentId,new DateOnly(2026,7,19),"1100",400m,"00126","Same-day secretary edit"),secretary);
    var savedDeposit=(await vouchers.GetDepositsAsync()).First(x=>x.DocumentNumber=="00001");
    try{await vouchers.UpdateDepositAsync(new(savedDeposit.Id,savedDeposit.DocumentNumber,savedDeposit.Date,savedDeposit.DepositType,savedDeposit.Destination,savedDeposit.ProofReference,savedDeposit.Amount,"Secretary edit"),secretary);failures.Add("Secretary was allowed to edit a saved deposit voucher.");}catch(UnauthorizedAccessException){}
    await vouchers.UpdateDepositAsync(new(savedDeposit.Id,savedDeposit.DocumentNumber,savedDeposit.Date,savedDeposit.DepositType,savedDeposit.Destination,savedDeposit.ProofReference,savedDeposit.Amount,"Administrator corrected deposit"),developmentUser);
    var savedCash=(await vouchers.GetCashVouchersAsync()).First(x=>x.DocumentNumber=="00001");
    try{await vouchers.UpdateCashVoucherAsync(new(savedCash.Id,savedCash.DocumentNumber,savedCash.Date,savedCash.Payee,"5100",savedCash.Particulars,savedCash.CheckNumber,savedCash.BankAccount,savedCash.Amount),secretary);failures.Add("Secretary was allowed to edit a saved cash voucher.");}catch(UnauthorizedAccessException){}
    await vouchers.UpdateCashVoucherAsync(new(savedCash.Id,savedCash.DocumentNumber,savedCash.Date,savedCash.Payee,"5100","Administrator corrected office supplies",savedCash.CheckNumber,savedCash.BankAccount,savedCash.Amount),developmentUser);
    try
    {
        await financial.ReverseAsync(paymentId, "Unauthorized correction", secretary with{UserId=Guid.NewGuid()});
        failures.Add("Secretary was allowed to reverse another user's posted transaction.");
    }
    catch (UnauthorizedAccessException) { }
    await financial.ReverseAsync(paymentId, "Correcting entry test", developmentUser);
    account = await financial.GetAccountAsync("A07-4");
    Check(account.PaymentsAndCredits == 0m && account.Balance == 1000m,
        "Administrator reversal did not restore the account balance.");
    var register=await financial.GetTransactionsAsync(new DateOnly(2026,7,19),DateOnly.FromDateTime(DateTime.Today));
    Check(register.Items.Count==1 && register.Charges==0m && register.Payments==0m && register.Donations==200m && register.TotalReceipts==200m,
        "Date-filtered receipt-only register was incorrect.");

    var annualRecords=new AnnualMaintenanceRecordsService(databasePath);
    await annualRecords.SetRateAndAssessAsync(2027,3000m,new DateOnly(2027,3,31),secretary);
    var annualOverview=await annualRecords.GetOverviewAsync(2027);
    Check(annualOverview.Rows.Count==1&&annualOverview.Rows[0].Balance==3000m&&annualOverview.TotalOutstanding==3000m,
        "Annual maintenance assessment was not created for the assigned niche.");
    account=await financial.GetAccountAsync("A07-4");
    Check(account.Transactions.Any(x=>x.Kind==TransactionKind.Charge&&x.AccountCode=="1200"&&x.Amount==3000m),
        "Annual assessment did not automatically post a donor account charge.");
    await financial.PostAsync(new PostAccountTransactionRequest("A07-4",TransactionKind.Payment,
        new DateOnly(2027,2,1),"1200",3000m,"00129","Annual maintenance payment"),secretary);
    annualOverview=await annualRecords.GetOverviewAsync(2027);
    Check(annualOverview.Rows.Count==0&&annualOverview.TotalOutstanding==0m,
        "Paid annual maintenance assessment remained in the collection display.");
    await annualRecords.RecordAdvancePaymentAsync("A07-4",2028,3000m,"00128",secretary);
    await annualRecords.SetRateAndAssessAsync(2028,4000m,new DateOnly(2028,3,31),developmentUser);
    annualOverview=await annualRecords.GetOverviewAsync(2028);
    Check(annualOverview.Rows.Count==0&&annualOverview.TotalOutstanding==0m,
        "Qualifying advance payment was not protected from the future rate increase.");
    var receiptOrderedRegister=await financial.GetTransactionsAsync(new DateOnly(2026,7,1),new DateOnly(2027,12,31));
    Check(receiptOrderedRegister.Items.Select(x=>DocumentNumber.ParseSequence(x.ReceiptNumber!)).SequenceEqual(receiptOrderedRegister.Items.Select(x=>DocumentNumber.ParseSequence(x.ReceiptNumber!)).OrderBy(x=>x)),
        "Receipts Register was not sorted from the lowest to greatest receipt number.");
    try{await annualRecords.SetRateAndAssessAsync(2028,4500m,new DateOnly(2028,3,31),secretary);failures.Add("Secretary was allowed to correct an existing annual rate.");}
    catch(UnauthorizedAccessException) { }
    await financial.PostAsync(new PostAccountTransactionRequest("A07-4",TransactionKind.Donation,
        new DateOnly(2028,12,15),"4200",1000m,"00130","Advance annual maintenance payment for 2029"),secretary);
    await annualRecords.SetRateAndAssessAsync(2029,3000m,new DateOnly(2029,1,31),developmentUser);
    annualOverview=await annualRecords.GetOverviewAsync(2029);
    Check(annualOverview.Rows.Count==1&&annualOverview.Rows[0].AppliedAdvance==1000m&&annualOverview.Rows[0].Balance==2000m,
        "Year-specific annual maintenance income was not applied before creating the annual maintenance receivable.");
    account=await financial.GetAccountAsync("A07-4");
    Check(account.Transactions.Any(x=>x.Kind==TransactionKind.Charge&&x.AccountCode=="1200"&&x.Amount==2000m&&x.Description?.Contains("2029")==true),
        "Annual maintenance assessment did not charge only the unpaid shortfall to account 1200.");
    var annualInvoice=await financial.GetOrCreateAnnualMaintenanceInvoiceAsync("A07-4",2029,new DateOnly(2026,7,25),new DateOnly(2029,1,31),2000m,developmentUser);
    var refreshedAnnualInvoice=await financial.GetOrCreateAnnualMaintenanceInvoiceAsync("A07-4",2029,new DateOnly(2026,7,25),new DateOnly(2029,2,15),1500m,developmentUser);
    Check(annualInvoice.Id==refreshedAnnualInvoice.Id&&annualInvoice.InvoiceNumber==refreshedAnnualInvoice.InvoiceNumber&&refreshedAnnualInvoice.Total==1500m,
        "Annual maintenance reminder did not reuse its invoice number and refresh the current balance.");
    var managedInvoices=await financial.SearchInvoicesAsync(new DateOnly(2026,1,1),new DateOnly(2030,12,31),"Annual Maintenance",true);
    Check(managedInvoices.Any(x=>x.Id==annualInvoice.Id&&x.NicheCode=="A07-4"),"Accounting Invoice Management search did not return the annual invoice.");
    var managedDetail=await financial.GetInvoiceAsync(annualInvoice.Id);
    await financial.UpdateInvoiceAsync(annualInvoice.Id,managedDetail.InvoiceDate,new DateOnly(2029,2,28),"Issued",[new InvoiceLine("1200","Annual Maintenance Fee – 2029",1400m)],developmentUser);
    Check((await financial.GetInvoiceAsync(annualInvoice.Id)).Total==1400m,"Administrator invoice update did not save the edited line amount.");
    try{await financial.UpdateInvoiceAsync(annualInvoice.Id,managedDetail.InvoiceDate,new DateOnly(2029,2,28),"Issued",[new InvoiceLine("1200","Annual Maintenance Fee – 2029",1400m)],secretary);failures.Add("Secretary was allowed to edit an invoice through Accounting Invoice Management.");}catch(UnauthorizedAccessException){}

    await records.UpdateCustomerAsync(new UpdateCustomerRequest(profile.CustomerId!.Value,"Test Donor Updated",
        "09171111111","updated@example.test","Updated Address","Corrected profile"),developmentUser);
    profile=await records.GetNicheProfileAsync("A07-4");
    Check(profile.CustomerName=="Test Donor Updated" && profile.Email=="updated@example.test",
        "Administrator donor profile update failed.");
    await records.UpdateCustomerAsync(new UpdateCustomerRequest(profile.CustomerId!.Value,"Secretary Edit",
        "09172222222","secretary-edit@example.test","Secretary Updated Address","Secretary profile update"),secretary);
    profile=await records.GetNicheProfileAsync("A07-4");
    Check(profile.CustomerName=="Secretary Edit" && profile.Email=="secretary-edit@example.test",
        "Secretary donor profile update failed.");

    await records.CreateBlockAsync(new("K","Temporary Test Block"),developmentUser);
    try{await records.RenameBlockAsync("K","Unauthorized Rename",secretary);failures.Add("Secretary was allowed to rename a columbary block.");}catch(UnauthorizedAccessException){}
    await records.RenameBlockAsync("K","Renamed Test Block",developmentUser);
    Check((await records.GetBlocksAsync()).Single(x=>x.Code=="K").Name=="Renamed Test Block","Administrator block rename was not saved.");
    await records.DeleteBlockAsync("K",developmentUser);
    await records.RenameBlockAsync("A","Renamed Profile Block",developmentUser);
    Check((await records.GetNicheProfileAsync("A07-4")).BlockName=="Renamed Profile Block","Donor profile did not use the current block name.");
    await records.RenameBlockAsync("A","Sister Lucia",developmentUser);

    await records.SetStructuralAvailabilityAsync("B01-1", true, developmentUser);
    var afterStructuralChange = await records.GetDashboardAsync();
    Check(afterStructuralChange.TotalAssignable == 3499,
        "Non-Assignable position was not excluded from total niches.");
    try
    {
        await records.SetStructuralAvailabilityAsync("B01-2", true, secretary);
        failures.Add("Secretary was allowed to change structural niche availability.");
    }
    catch (UnauthorizedAccessException) { }
    await records.SetStructuralAvailabilityAsync("B01-1", false, developmentUser);

    await records.RecordIntermentAsync(new NewIntermentRequest(
        "A07-4", "Test Interred Person", null,null,new DateOnly(2026, 7, 19), null), developmentUser);
    await records.RecordIntermentAsync(new NewIntermentRequest(
        "A07-4", "Scheduled Person", new DateOnly(2026, 7, 20),new TimeOnly(9,30),null,null), developmentUser);
    var schedules = await records.GetScheduledIntermentsAsync();
    Check(schedules.Count == 1 && schedules[0].InterredName == "Scheduled Person"&&schedules[0].ScheduledTime==new TimeOnly(9,30)&&schedules[0].Status=="Overdue",
        "Scheduled interment time or overdue notification was not retained.");
    profile = await records.GetNicheProfileAsync("A07-4");
    Check(profile.ScheduledInterments.Count == 1 &&
          profile.ScheduledInterments[0].InterredName == "Scheduled Person",
        "Pending interment schedule did not appear in the donor profile.");
    await records.CompleteScheduledIntermentAsync(schedules[0].Id, new DateOnly(2026, 7, 20), developmentUser);
    Check((await records.GetScheduledIntermentsAsync()).Count == 0,
        "Completed interment remained in schedule notifications.");
    profile = await records.GetNicheProfileAsync("A07-4");
    Check(profile.InterredCount == 2 && profile.InterredNames.Contains("Test Interred Person")
        && profile.InterredNames.Contains("Scheduled Person"),
        "Donor profile did not include completed interment names.");
    Check(profile.CompletedInterments.Any(x => x.InterredName == "Scheduled Person" &&
          x.IntermentDate == new DateOnly(2026, 7, 20)),
        "Donor profile did not include the completed interment date.");
    Check(profile.ScheduledInterments.Count == 0,
        "Completed interment remained scheduled in the donor profile.");
    var editableInterment=await records.RecordIntermentAsync(new NewIntermentRequest("A07-4","Editable Schedule",new DateOnly(2026,8,1),new TimeOnly(10,0),null,"Initial"),secretary);
    await records.UpdateIntermentAsync(new(editableInterment,"Corrected Schedule",new DateOnly(2026,8,2),new TimeOnly(13,30),null,"Secretary correction"),secretary);
    Check((await records.GetIntermentRecordsAsync("Corrected Schedule")).Single() is {ScheduledDate:var editedDate,ScheduledTime:var editedTime}&&editedDate==new DateOnly(2026,8,2)&&editedTime==new TimeOnly(13,30),"Secretary could not edit an interment date and time.");
    await records.DeleteIntermentAsync(editableInterment,"Schedule cancelled",secretary);
    Check((await records.GetIntermentRecordsAsync("Corrected Schedule")).Count==0,"Secretary could not delete an interment record.");
    var finalDashboard = await records.GetDashboardAsync();
    Check(finalDashboard.Customers == 2, "Dashboard customer total did not include the retained unassigned donor.");
    Check(finalDashboard.Occupied == 1, "Interment did not update niche occupancy.");
    Check(finalDashboard.AvailableUrnSpaces == 13_998, "Completed interments did not consume urn spaces.");
    var accounting=new AccountingService(databasePath);
    await accounting.EnsureReadyAsync();
    var trustReceiptId=await financial.PostTrustFundReceiptAsync(new("A07-4",new DateOnly(2030,1,15),"1300",500m,"2200",400m,"00999","Flower and candle holder cost recovery and trust allocation"),developmentUser);
    var trustJournal=(await accounting.GetAllJournalTransactionsAsync(new DateOnly(2030,1,15),new DateOnly(2030,1,15),"Flower and candle holder")).First(x=>x.Source=="Receipt / Donor Account");
    var trustLines=(await accounting.GetJournalEntryAsync(trustJournal.JournalId)).Lines;
    Check(trustLines.Any(x=>x.AccountCode=="1000"&&x.Debit==900m)&&trustLines.Any(x=>x.AccountCode=="1300"&&x.Credit==500m)&&trustLines.Any(x=>x.AccountCode=="2200"&&x.Credit==400m),
        "Two-part receipt did not debit Cash-on-Hand and credit both cost recovery and Columbary Trust Fund.");
    var cashBasisIncome=await accounting.GetCashBasisIncomeAsync(new DateOnly(2026,7,1),new DateOnly(2026,7,31));
    Check(cashBasisIncome.Rows.Any(x=>x.AccountCode=="4100"&&x.Collected==200m)&&cashBasisIncome.Rows.Any(x=>x.AccountCode=="4200"&&x.Collected==3000m)&&cashBasisIncome.TotalCollected==3200m&&cashBasisIncome.Rate==30m&&cashBasisIncome.RcbnIncomeTax==960m,
        $"Monthly cash-basis income mismatch: total {cashBasisIncome.TotalCollected:N2}, rate {cashBasisIncome.Rate:N2}%, RCBN {cashBasisIncome.RcbnIncomeTax:N2}; rows {string.Join(", ",cashBasisIncome.Rows.Select(x=>$"{x.AccountCode}={x.Collected:N2}"))}.");
    var cashBasisDetails=await accounting.GetCashBasisIncomeDetailsAsync(new DateOnly(2026,7,1),new DateOnly(2026,7,31),"4100");
    Check(cashBasisDetails.Count==1&&cashBasisDetails[0].Amount==200m&&cashBasisDetails[0].ReceiptNumber=="00127"&&cashBasisDetails.Sum(x=>x.Amount)==cashBasisIncome.Rows.Single(x=>x.AccountCode=="4100").Collected,
        "Cash-basis income drill-down did not reconcile to its selected income-account total.");
    await accounting.SaveRcbnIncomeTaxRateAsync(new DateOnly(2026,7,1),25m,developmentUser);
    cashBasisIncome=await accounting.GetCashBasisIncomeAsync(new DateOnly(2026,7,1),new DateOnly(2026,7,31));
    Check(cashBasisIncome.Rate==25m&&cashBasisIncome.RcbnIncomeTax==800m&&cashBasisIncome.NetAfterRcbn==2400m,
        $"Month-effective RCBN mismatch: total {cashBasisIncome.TotalCollected:N2}, rate {cashBasisIncome.Rate:N2}%, RCBN {cashBasisIncome.RcbnIncomeTax:N2}, net {cashBasisIncome.NetAfterRcbn:N2}.");
    try{await accounting.SaveRcbnIncomeTaxRateAsync(new DateOnly(2026,8,1),20m,secretary);failures.Add("Secretary was allowed to change the Income Tax to RCBN percentage.");}catch(UnauthorizedAccessException){}
    var supplierId=await accounting.SaveSupplierAsync(new SupplierServiceInput(null,"Test Memorial Supplier","Candles, flowers, and engraving","Maria Santos","09171234567","supplier@example.test","Test Address","TIN-001","30 days","Smoke-test supplier",true),secretary);
    var suppliers=await accounting.GetSuppliersAsync("Memorial");
    Check(suppliers.Count==1&&suppliers[0].Id==supplierId&&suppliers[0].GoodsOrServices=="Candles, flowers, and engraving","Supplier and service-provider record was not saved or found.");
    await accounting.SaveSupplierAsync(new SupplierServiceInput(supplierId,"Test Memorial Supplier","Candles and engraving","Maria Santos","09171234567","supplier@example.test","Test Address","TIN-001","15 days","Administrator-corrected terms",true),developmentUser);
    suppliers=await accounting.GetSuppliersAsync("Candles and engraving");
    Check(suppliers.Count==1&&suppliers[0].PaymentTerms=="15 days","Supplier and service-provider record was not updated.");
    var reconciliationDate=new DateOnly(2026,7,31);
    await accounting.SaveBankReconciliationAsync(new BankReconciliationInput(reconciliationDate,5000m,1000m,250m,50m,25m,0m,0m,"July bank reconciliation test"),developmentUser);
    var reconciliation=await accounting.GetBankReconciliationAsync(reconciliationDate);
    Check(reconciliation.BankStatementBalance==5000m&&reconciliation.DepositsInTransit==1000m&&reconciliation.OutstandingChecks==250m&&reconciliation.BankCharges==50m&&reconciliation.InterestIncome==25m&&reconciliation.PreparedBy==developmentUser.DisplayName,"Bank reconciliation inputs were not saved and reloaded correctly.");
    await accounting.RecordInventoryMovementAsync(new DateOnly(2026,7,1),"Stock In",10,1000m,"Opening count supported by opening JV",developmentUser);
    await accounting.RecordInventoryMovementAsync(new DateOnly(2026,7,22),"Sale",3,null,"Three sets sold during July",secretary);
    var inventory=await accounting.GetInventoryAsync();
    Check(inventory.QuantityOnHand==7&&inventory.InventoryValue==7000m&&inventory.UnpostedUnitsSold==3&&inventory.UnpostedCostOfSales==3000m,"Inventory movements did not calculate quantity, value, or pending cost of sales correctly.");
    Check(inventory.Movements.Single(x=>x.MovementType=="Stock In").PostingStatus=="Recorded"&&inventory.Movements.Single(x=>x.MovementType=="Sale").PostingStatus=="Pending","Inventory status did not distinguish recorded stock-in from an unposted sale.");
    var stockIn=inventory.Movements.Single(x=>x.MovementType=="Stock In");
    try{await accounting.UpdateInventoryMovementAsync(stockIn.Id,stockIn.Date,"Stock In",11,1000m,"Unauthorized secretary correction",secretary);failures.Add("Secretary was allowed to edit inventory.");}catch(UnauthorizedAccessException){}
    await accounting.UpdateInventoryMovementAsync(stockIn.Id,stockIn.Date,"Stock In",11,1000m,"Administrator correction test",developmentUser);
    Check((await accounting.GetInventoryAsync()).QuantityOnHand==8,"Administrator inventory correction was not saved.");
    await accounting.UpdateInventoryMovementAsync(stockIn.Id,stockIn.Date,"Stock In",10,1000m,"Opening count supported by opening JV",developmentUser);
    var donationJournal=(await accounting.GetAllJournalTransactionsAsync(new DateOnly(2026,7,19),new DateOnly(2026,7,19),"General donation")).FirstOrDefault();
    Check(donationJournal is not null,"Donation did not automatically create a journal entry.");
    if(donationJournal is not null){var donationLines=(await accounting.GetJournalEntryAsync(donationJournal.JournalId)).Lines;Check(donationLines.Any(x=>x.AccountCode=="1000"&&x.Debit==200m)&&donationLines.Any(x=>x.AccountCode=="4100"&&x.Credit==200m),"Donation journal entry did not debit Cash on Hand and credit donation income.");}
    var depositJournal=(await accounting.GetAllJournalTransactionsAsync(new DateOnly(2026,7,19),new DateOnly(2026,7,19),"Administrator corrected deposit")).FirstOrDefault();
    Check(depositJournal is not null,"Deposit did not automatically create a journal entry.");
    if(depositJournal is not null){var depositLines=(await accounting.GetJournalEntryAsync(depositJournal.JournalId)).Lines;Check(depositLines.Any(x=>x.AccountCode=="1020"&&x.Debit==1500m)&&depositLines.Any(x=>x.AccountCode=="1000"&&x.Credit==1500m),"Deposit journal entry did not debit Cash in Bank and credit Cash on Hand.");}
    var expenseJournal=(await accounting.GetAllJournalTransactionsAsync(new DateOnly(2026,7,19),new DateOnly(2026,7,19),"Administrator corrected office supplies")).FirstOrDefault();
    Check(expenseJournal is not null,"Cash/check voucher did not automatically create a journal entry.");
    if(expenseJournal is not null){var expenseLines=(await accounting.GetJournalEntryAsync(expenseJournal.JournalId)).Lines;Check(expenseLines.Any(x=>x.AccountCode=="5100"&&x.Debit==750m)&&expenseLines.Any(x=>x.AccountCode=="1020"&&x.Credit==750m),"Cash/check voucher did not debit expense and credit Cash in Bank.");}
    var payrollJournal=(await accounting.GetAllJournalTransactionsAsync(new DateOnly(2026,7,19),new DateOnly(2026,7,19),"Salary deductions including healthcare benefit payable")).FirstOrDefault();
    Check(payrollJournal is not null,"Salary voucher with employee deduction did not create a journal entry.");
    if(payrollJournal is not null){var lines=(await accounting.GetJournalEntryAsync(payrollJournal.JournalId)).Lines;Check(lines.Any(x=>x.AccountCode=="5110"&&x.Debit==1000m)&&lines.Where(x=>x.AccountCode=="2000").Sum(x=>x.Credit)==425m&&lines.Any(x=>x.AccountCode=="1020"&&x.Credit==575m),"Salary deduction journal did not consolidate deductions to Accounts Payable and preserve net Cash-in-Bank.");}
    var sssRemittance=(await accounting.GetAllJournalTransactionsAsync(new DateOnly(2026,7,20),new DateOnly(2026,7,20),"Remittance of SSS contributions")).FirstOrDefault();
    Check(sssRemittance is not null,"SSS payable remittance did not create a journal entry.");if(sssRemittance is not null){var lines=(await accounting.GetJournalEntryAsync(sssRemittance.JournalId)).Lines;Check(lines.Any(x=>x.AccountCode=="2000"&&x.Debit==100m)&&lines.Any(x=>x.AccountCode=="1020"&&x.Credit==100m),"SSS remittance did not debit Accounts Payable and credit Cash-in-Bank.");}
    var allJournalLines=await accounting.GetAllJournalTransactionsAsync(new DateOnly(2026,7,19),new DateOnly(2026,7,19));
    Check(allJournalLines.Count>=6&&allJournalLines.Sum(x=>x.Debit)==allJournalLines.Sum(x=>x.Credit)
        &&allJournalLines.Any(x=>x.Source=="Receipt / Donor Account")&&allJournalLines.Any(x=>x.Source=="Deposit Voucher")&&allJournalLines.Any(x=>x.Source=="Check Voucher"),
        "All Transactions Journal did not combine balanced entries from every transaction source.");
    var receiptSundries=await financial.GetReceiptSundriesAsync(new DateOnly(2026,7,1),new DateOnly(2026,7,31));
    Check(receiptSundries.Any(x=>x.AccountCode=="4100"&&x.Amount==200m)&&receiptSundries.Sum(x=>x.Amount)==3200m,"Receipts Sundries did not subtotal supporting credit accounts for the selected range.");
    var disbursementSundries=await vouchers.GetDisbursementSundriesAsync(new DateOnly(2026,7,19),new DateOnly(2026,7,20));
    Check(disbursementSundries.Any(x=>x.AccountCode=="5100"&&x.Amount==750m)&&disbursementSundries.Sum(x=>x.Amount)>=2750m,"Disbursement Sundries did not subtotal voucher debit accounts for the selected range.");
    var chart=await accounting.GetAccountsAsync();
    var expectedCodes=new[]{"1000","1010","1020","1100","1200","1300","1310","1320","1400","2000","2100","2200","2400","3000","3010","3990","4100","4200","4900","5100","5110","5120","5200","5210","5220","5230","5240","5250","5290","5295"};
    Check(chart.Select(x=>x.Code).OrderBy(x=>x).SequenceEqual(expectedCodes.OrderBy(x=>x)),
        "Chart of Accounts did not include required cash, equity, and income accounts.");
    Check((await accounting.GetAccountsAsync(true)).All(x=>x.Code!="4210"),"Obsolete account 4210 was not permanently removed after consolidation into 4200.");
    try{await accounting.SaveAccountAsync(new AccountingAccount("5300","Test Expense","Test","Expense","Debit",false,true),secretary);failures.Add("Secretary was allowed to redefine the Chart of Accounts.");}catch(UnauthorizedAccessException){}
    await accounting.SaveAccountAsync(new AccountingAccount("5300","Updated Community Program Expense","Operating Expenses","Expense","Debit",false,true,"Updated intended use"),developmentUser);
    Check((await accounting.GetAccountsAsync(true)).Single(x=>x.Code=="5300").Name=="Updated Community Program Expense","Administrator could not update a newly added account.");
    await accounting.EnsureReadyAsync();
    Check((await accounting.GetAccountsAsync(true)).Any(x=>x.Code=="5300"&&x.IsActive),"Administrator-added account was removed during Chart of Accounts refresh.");
    Check((await vouchers.GetVoucherAccountCodesAsync()).Any(x=>x.Code=="5300"&&x.Name=="Updated Community Program Expense"),"New expense account did not refresh into voucher dropdown data.");
    await accounting.SaveAccountAsync(new AccountingAccount("4910","Special Program Receipts","Other Receipts","Revenue","Credit",false,true,"Receipts restricted to the special program."),developmentUser);
    await accounting.EnsureReadyAsync();
    Check((await financial.GetAccountCodesAsync(TransactionKind.Payment)).Any(x=>x.Code=="4910"&&x.Name=="Special Program Receipts"),"New revenue account did not refresh into receipt dropdown data.");
    await accounting.SaveAccountAsync(new AccountingAccount("5120","Updated Employee Benefits","Expenses","Expense","Debit",false,true),developmentUser);
    Check((await vouchers.GetVoucherAccountCodesAsync()).Any(x=>x.Code=="5120"&&x.Name=="Updated Employee Benefits"),"Renamed approved account description did not refresh in dropdown data.");
    try{await accounting.PostJournalVoucherAsync("00001",new DateOnly(2026,7,20),null,"Unbalanced test",[new("1000",100m,0),new("3000",0,90m)],secretary);failures.Add("Unbalanced journal voucher was posted.");}catch(InvalidOperationException){}
    var journalId=await accounting.PostJournalVoucherAsync("00001",new DateOnly(2026,7,20),"OPEN","Balanced opening entry",[new("1000",100m,0),new("3000",0,100m)],secretary);
    var journalDetail=await accounting.GetJournalEntryAsync(journalId);
    Check(journalDetail.Lines.Count==2&&journalDetail.Header.TotalDebit==journalDetail.Header.TotalCredit,
        "Balanced Journal Voucher did not post correctly.");
    await accounting.UpdateJournalVoucherAsync(journalId,new DateOnly(2026,7,21),"OPEN-EDIT","Administrator corrected opening entry",[new("1000",125m,0),new("3000",0,125m)],developmentUser);
    journalDetail=await accounting.GetJournalEntryAsync(journalId);
    Check(journalDetail.Header.Date==new DateOnly(2026,7,21)&&journalDetail.Header.TotalDebit==125m,"Administrator could not edit a manual Journal Voucher.");
    try{await accounting.UpdateJournalVoucherAsync(journalId,new DateOnly(2026,7,21),null,"Secretary edit",[new("1000",125m,0),new("3000",0,125m)],secretary);failures.Add("Secretary was allowed to edit a posted Journal Voucher.");}catch(UnauthorizedAccessException){}
    Check((await accounting.GetLedgerAsync("1000",new DateOnly(2026,1,1),new DateOnly(2026,12,31))).Any(x=>x.DocumentNumber=="00001"&&x.Debit==125m),
        "General Ledger did not include the posted Journal Voucher.");
    await accounting.PostJournalVoucherAsync("00002",new DateOnly(2026,7,1),"PETTY CASH OPENING","Beginning balance of Petty Cash",[new("1010",20000m,0),new("3000",0,20000m)],developmentUser);
    await accounting.EnsureReadyAsync();
    Check((await vouchers.GetPettyCashBalanceAsync(new DateOnly(2026,7,1),new DateOnly(2026,7,31))).OpeningBalance==20000m,
        "Startup Chart of Accounts migration moved the valid 1010 Petty Cash opening journal away from its ledger.");
    var accountingTrialBalance=await reports.GenerateAsync("Trial Balance",new DateOnly(2026,1,1),new DateOnly(2026,12,31));
    Check(accountingTrialBalance.TotalDebit==accountingTrialBalance.TotalCredit,
        "Double-entry Trial Balance was not balanced.");
    var balanceSheet=await accounting.GetBalanceSheetAsync(new DateOnly(2026,12,31));
    Check(balanceSheet.Any(x=>x.Classification=="Asset")&&balanceSheet.Any(x=>x.Classification=="Equity"),
        "Accounting Balance Sheet did not show asset and fund-balance accounts.");
    var ownersEquity=await accounting.GetOwnersEquityAsync(new DateOnly(2026,7,1),new DateOnly(2026,12,31));
    Check(ownersEquity.EndingFund==ownersEquity.BeginningFund+ownersEquity.PriorPeriodAdjustments+ownersEquity.OtherFundMovements+ownersEquity.CurrentSurplus,
        "Statement of Owner's Equity did not reconcile beginning fund, movements, surplus, and ending fund.");
    var aging=await accounting.GetReceivableAgingAsync(new DateOnly(2026,12,31));
    Check(aging.All(x=>x.Total==x.Current+x.Days1To30+x.Days31To60+x.Days61To90+x.Over90),
        "Accounts Receivable Aging Summary bucket totals did not reconcile.");
    var auditTrail=new AuditTrailService(databasePath);
    var auditItems=await auditTrail.SearchAsync(new DateOnly(2026,1,1),new DateOnly(2028,12,31),"00001",developmentUser);
    Check(auditItems.Any(x=>x.EntityType is "DepositVoucher" or "CashCheckVoucher" or "JournalVoucher"),"Audit Trail keyword search did not find changed documents.");
    try{await auditTrail.SearchAsync(new DateOnly(2026,1,1),new DateOnly(2028,12,31),null,secretary);failures.Add("Secretary was allowed to view the administrator Audit Trail.");}catch(UnauthorizedAccessException){}
    var backupDirectory=Path.Combine(Path.GetTempPath(),$"columbary-backup-test-{Guid.NewGuid():N}");
    var backupService=new BackupService(databasePath,Path.Combine(Path.GetTempPath(),"missing-print-templates.json"));
    var backupReceipt=await backupService.CreateVerifiedBackupAsync(backupDirectory,developmentUser.UserId);
    await accounting.LockThroughAsync(new DateOnly(2026,7,19),"Month-end test lock after verified backup",developmentUser);
    Check((await accounting.GetPeriodStatusAsync()).LockedThrough==new DateOnly(2026,7,19),"Accounting period lock was not saved.");
    try{await accounting.PostJournalVoucherAsync("00002",new DateOnly(2026,7,19),"LOCKED","Should be blocked by period lock",[new("1000",10m,0),new("3000",0,10m)],developmentUser);failures.Add("A Journal Voucher was posted inside a locked accounting period.");}catch(InvalidOperationException){}
    await annualRecords.SetRateAndAssessAsync(2026,1000m,new DateOnly(2026,8,24),developmentUser);
    account=await financial.GetAccountAsync("A07-4");
    Check(account.Transactions.Any(x=>x.Kind==TransactionKind.Charge&&x.AccountCode=="1200"&&x.Date==DateOnly.FromDateTime(DateTime.Today)&&x.Description=="Annual maintenance fee - 2026"),
        "Annual maintenance assessment was not posted on the date Set Rate and Assess was performed.");
    var itemizedNumber=await vouchers.SuggestDocumentNumberAsync(true);
    await vouchers.SaveItemizedCashVoucherAsync(itemizedNumber,new DateOnly(2035,1,15),"Company A","CHK-ITEMIZED","Operating Bank",
        [new("5210","Telephone and Communications Expense","Telephone service",4912m),new("5230","Transportation and Delivery Expense","Transportation expense",500m)],developmentUser);
    var itemizedVoucher=(await vouchers.GetCashVouchersAsync(new DateOnly(2035,1,15),new DateOnly(2035,1,15),"Company A")).Single();
    var itemizedLines=await vouchers.GetCashVoucherLinesAsync(itemizedVoucher.Id);
    Check(itemizedVoucher.Amount==5412m&&itemizedLines.Count==2&&itemizedLines.Sum(x=>x.Amount)==5412m,"Multi-line Check Voucher did not retain its expense breakdown and total.");
    await vouchers.UpdateItemizedCashVoucherAsync(itemizedVoucher.Id,itemizedNumber,new DateOnly(2035,1,15),"Company A","CHK-ITEMIZED","Operating Bank",
        [new("5210","Telephone and Communications Expense","Telephone service corrected",4900m),new("5230","Transportation and Delivery Expense","Transportation expense",600m)],developmentUser);
    itemizedLines=await vouchers.GetCashVoucherLinesAsync(itemizedVoucher.Id);
    var itemizedJournal=(await accounting.GetAllJournalTransactionsAsync(new DateOnly(2035,1,15),new DateOnly(2035,1,15),itemizedNumber)).ToList();
    Check(itemizedLines.Sum(x=>x.Amount)==5500m&&itemizedJournal.Where(x=>x.AccountCode is "5210" or "5230").Sum(x=>x.Debit)==5500m&&itemizedJournal.Where(x=>x.AccountCode=="1020").Sum(x=>x.Credit)==5500m,"Editing an itemized Check Voucher did not rebuild its balanced journal.");
    await accounting.UnlockPeriodAsync("Testing completed; reopen before restore",developmentUser);
    Check((await accounting.GetPeriodStatusAsync()).LockedThrough is null,"Accounting period did not unlock with an audit reason.");
    Check(File.Exists(backupReceipt.FilePath)&&new FileInfo(backupReceipt.FilePath).Length>0&&backupReceipt.Sha256.Length==64,"Verified backup package was not created correctly.");
    var restoreReceipt=await backupService.RestoreVerifiedBackupAsync(backupReceipt.FilePath);
    Check(File.Exists(restoreReceipt.SafetyCopyPath)&&restoreReceipt.ChangeSequence==backupReceipt.ChangeSequence,
        "Verified backup restoration did not retain a safety copy or restore the expected sequence.");
    File.Delete(restoreReceipt.SafetyCopyPath);
    Directory.Delete(backupDirectory,true);
}
finally
{
    foreach (var suffix in new[] { "", "-shm", "-wal" })
    {
        var path = databasePath + suffix;
        if (File.Exists(path)) File.Delete(path);
    }
}

if (failures.Count > 0)
{
    Console.Error.WriteLine(string.Join(Environment.NewLine, failures));
    return 1;
}

Console.WriteLine("All Columbary Milestone 10 workflow tests passed.");
return 0;

void Check(bool condition, string message)
{
    if (!condition) failures.Add(message);
}

