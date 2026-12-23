using Stripe;
using Stripe.Checkout;

sealed class Billing
{
    readonly string? price=Environment.GetEnvironmentVariable("STRIPE_PRICE_ID");
    readonly StripeClient? stripe;
    readonly string origin;
    readonly SemaphoreSlim gate=new(1,1);
    public bool Ready=>stripe!=null;
    public Billing(string origin)
    {
        this.origin=origin;
        string? key=Environment.GetEnvironmentVariable("STRIPE_SECRET_KEY");
        if(!string.IsNullOrWhiteSpace(key)&&price?.StartsWith("price_")==true)
        {
            if(!origin.StartsWith("https://")&&!key.StartsWith("sk_test_"))throw new InvalidOperationException("Live payments require HTTPS");
            stripe=new StripeClient(key);
        }
    }
    internal static bool Matches(Price? p,string id)=>p is {Currency:"usd",UnitAmount:500,Recurring.Interval:"month",Recurring.IntervalCount:1} && p.Id==id;
    internal static bool Paid(Subscription sub,string id,DateTime utc)=>
        sub.Status=="active" && sub.LatestInvoice is {Status:"paid",AmountPaid:>=500,Currency:"usd"} &&
        sub.Items.Data.Any(i=>i.CurrentPeriodEnd>utc && Matches(i.Price,id));
    async Task<List<Subscription>> List(string customer)
    {
        var list=await new SubscriptionService(stripe).ListAsync(new(){Customer=customer,Price=price,Status="all",Limit=100,Expand=["data.latest_invoice"]});
        return list.Data;
    }
    public async Task<bool> Active(Member user)=>Ready && user.Customer!=null &&
        (await List(user.Customer)).Any(s=>Paid(s,price!,DateTime.UtcNow));
    public async Task<string> Start(Accounts accounts,HttpContext ctx)
    {
        await gate.WaitAsync(ctx.RequestAborted);
        try{
            var m=accounts.Read(ctx)??throw new InvalidOperationException();
            var plan=await new PriceService(stripe).GetAsync(price);
            if(!plan.Active||!Matches(plan,price!))throw new InvalidOperationException("Price mismatch");
            var customer=m.Customer;
            if(customer==null)
            {
                var created=await new CustomerService(stripe).CreateAsync(new(){Email=m.Email},new(){IdempotencyKey="rt-"+m.Id});
                customer=created.Id;accounts.Link(m,customer);
            }
            if((await List(customer)).Any(x=>x.Status is not ("canceled" or "incomplete_expired")))
                return await Portal(customer);
            var service=new SessionService(stripe);
            var open=await service.ListAsync(new(){Customer=customer,Status="open",Limit=30});
            var pending=open.Data.FirstOrDefault(x=>x.ClientReferenceId==m.Id && x.Mode=="subscription");
            if(pending!=null)return pending.Url;
            var checkout=await service.CreateAsync(new(){
                Mode="subscription",Customer=customer,ClientReferenceId=m.Id,
                LineItems=[new(){Price=price,Quantity=1}],
                SuccessUrl=origin+"/?checkout=success",CancelUrl=origin+"/?checkout=cancel"
            });
            return checkout.Url;
        }finally{gate.Release();}
    }
    public async Task<string> Portal(string customer)=>(await new Stripe.BillingPortal.SessionService(stripe).CreateAsync(new(){Customer=customer,ReturnUrl=origin+"/?account=1"})).Url;
}
