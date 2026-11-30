using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Web.Script.Serialization;
namespace JiliByliApp
{
    public static class Trace
    {
        public static void Call(object instance, [CallerMemberName] string method = "")
        {
            Console.ForegroundColor=ConsoleColor.DarkGreen;
            Console.WriteLine("  > "+instance.GetType().Name+"."+method); Console.ResetColor();
        }
    }
    internal static class Json
    {
        internal static string Encode(object value)
        {
            string json=new JavaScriptSerializer().Serialize(value);
            // Даты договора показываются как строки ГГГГ-ММ-ДД вместо формата /Date(...)/.
            return System.Text.RegularExpressions.Regex.Replace(json,@"\\/Date\((-?\d+)\)\\/",match=>
                new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddMilliseconds(Double.Parse(match.Groups[1].Value,CultureInfo.InvariantCulture)).ToLocalTime().ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
        }
        internal static Dictionary<string,object> Read(string value)
        {
            var data=new JavaScriptSerializer().DeserializeObject(value) as Dictionary<string,object>;
            Require(data!=null,"Ожидался JSON-объект.");return data;
        }
        internal static string Text(Dictionary<string,object> d,string key)
        {
            Require(d.ContainsKey(key)&&d[key]!=null,"Не указано поле: "+key);return Convert.ToString(d[key],CultureInfo.InvariantCulture);
        }
        internal static int Id(Dictionary<string,object> d,string key){return Int32.Parse(Text(d,key),CultureInfo.InvariantCulture);}
        internal static decimal Money(Dictionary<string,object> d,string key){return Decimal.Parse(Text(d,key),CultureInfo.InvariantCulture);}
        internal static bool Flag(Dictionary<string,object> d,string key){return Convert.ToBoolean(d[key],CultureInfo.InvariantCulture);}
        internal static DateTime Date(Dictionary<string,object> d,string key){return DateTime.ParseExact(Text(d,key),"yyyy-MM-dd",CultureInfo.InvariantCulture);}
        internal static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    }
    public class Role {public int Id;public string Name;}
    public class Profile {public int Id;public string Name;public Role Role;}
    public abstract class Document {public string Number;public string FileName;public int? SedDocumentId;}
    public class PropertyDocument:Document {public string Kind;}
    public class Photo {public string FileName;}
    public class Housing
    {
        public int Id;public int OwnerId;public string Address;public decimal MonthlyPrice;public string Status="На проверке";
        public List<PropertyDocument> Documents=new List<PropertyDocument>();public List<Photo> Photos=new List<Photo>();
        public void Publish(){Trace.Call(this);Json.Require(Status=="На проверке","Жильё не ожидает публикации.");Status="Доступно";}
        public void ChangeAvailability(string status)
        {
            Trace.Call(this);
            bool allowed=(Status=="Доступно"&&status=="Оформляется")||(Status=="Оформляется"&&status=="Сдано")||(Status=="Сдано"&&status=="Доступно");
            Json.Require(allowed,"Недопустимый переход жилья: "+Status+" → "+status);Status=status;
        }
    }
    public class Contract:Document
    {
        public DateTime StartDate;public DateTime EndDate;public decimal MonthlyRent;public decimal Deposit;
        public int Revision=1;public bool OwnerConfirmed;public bool TenantConfirmed;
    }
    // Документ-результат: банковские переводы выполняет внешняя система.
    public class Payment:Document
    {
        public int Id;public int DealId;public string ExternalPaymentId;public int BankType;
        public decimal Amount;public decimal Refunded;public string Status="Не проведена";
        public List<Dictionary<string,object>> Results=new List<Dictionary<string,object>>();
        public void SetResult(string paymentId,decimal amount,string status)
        {
            Trace.Call(this);Json.Require(!String.IsNullOrWhiteSpace(paymentId)&&amount>0,"Некорректный ответ банка.");
            Json.Require(status=="Успех"||status=="Отказ","Неизвестный статус оплаты.");Json.Require(Status!="Успех","Успешная оплата уже записана.");
            var previous=Results.FirstOrDefault(x=>(string)x["PaymentId"]==paymentId);
            if(previous!=null){Json.Require((decimal)previous["Amount"]==amount&&(string)previous["Status"]==status,"Противоречивый повторный ответ банка.");return;}
            Results.Add(new Dictionary<string,object>{{"PaymentId",paymentId},{"Amount",amount},{"Status",status}});
            ExternalPaymentId=paymentId;Amount=amount;Status=status;
        }
        public void RecordRefund(decimal amount)
        {
            Trace.Call(this);Json.Require(Status=="Успех"&&amount>=0&&Refunded+amount<=Amount,"Некорректная сумма возврата.");Refunded+=amount;
        }
    }
    public class Deal
    {
        public int Id;public int HousingId;public int OwnerId;public int TenantId;public int AgentId;
        public decimal MonthlyRent;public string Status="Заявка";public string TerminationReason;public Contract Contract;public Payment Payment;
        public void ApproveApplication(){Trace.Call(this);Json.Require(Status=="Заявка","Одобрить можно только новую заявку.");Status="Одобрена";}
        public void CreateContractDraft(DateTime start,DateTime end,decimal deposit)
        {
            Trace.Call(this);Json.Require(Status=="Одобрена","Нужна одобренная заявка.");Json.Require(end>start&&deposit>=0,"Проверьте даты и залог.");
            Contract=new Contract{FileName="contract-"+Id+".pdf",StartDate=start,EndDate=end,MonthlyRent=MonthlyRent,Deposit=deposit};Status="Ожидает подтверждений";
        }
        public void ConfirmTerms(int profileId)
        {
            Trace.Call(this);Json.Require(Status=="Ожидает подтверждений","Подтверждение сейчас недоступно.");
            if(profileId==OwnerId)Contract.OwnerConfirmed=true;else if(profileId==TenantId)Contract.TenantConfirmed=true;
            else throw new InvalidOperationException("Подтверждать условия могут только стороны.");
        }
        public void RecordPayment(string paymentId,decimal amount,string status)
        {
            Trace.Call(this);Json.Require(Status=="Ожидает подтверждений"&&Contract.OwnerConfirmed&&Contract.TenantConfirmed,"Требуются подтверждения обеих сторон.");
            Json.Require(amount==Contract.MonthlyRent+Contract.Deposit,"Сумма ответа банка не совпадает с условиями договора.");
            if(Payment!=null&&Payment.Status=="Успех")
            {Json.Require(Payment.ExternalPaymentId==paymentId&&Payment.Amount==amount&&status=="Успех","Оплата уже выполнена.");return;}
            if(Payment==null)Payment=new Payment{Id=Id,DealId=Id};Payment.SetResult(paymentId,amount,status);
        }
        public void FinalizeContract()
        {
            Trace.Call(this);Json.Require(Status=="Ожидает подтверждений","Завершение оформления сейчас недоступно.");
            Json.Require(Contract.OwnerConfirmed&&Contract.TenantConfirmed,"Нет подтверждений обеих сторон.");
            Json.Require(Payment!=null&&Payment.Status=="Успех","Арендатор ещё не оплатил договор.");Status="Действует";
        }
        public void RequestTermination(string reason)
        {
            Trace.Call(this);Json.Require(Status=="Действует","Расторжение доступно только для действующей сделки.");
            Json.Require(!String.IsNullOrWhiteSpace(reason),"Укажите причину.");TerminationReason=reason;Status="Расторжение запрошено";
        }
        public void Terminate(){Trace.Call(this);Json.Require(Status=="Расторжение запрошено","Нет запроса на расторжение.");Status="Завершена";}
    }
    public class UserRepository
    {
        private readonly List<Role> roles=new List<Role>{new Role{Id=1,Name="Арендодатель"},new Role{Id=2,Name="Арендатор"},new Role{Id=3,Name="Агент"}};
        private readonly List<Profile> profiles;
        public UserRepository()
        {
            profiles=new List<Profile>{new Profile{Id=11,Name="Олег",Role=roles[0]},new Profile{Id=21,Name="Ирина",Role=roles[1]},
                new Profile{Id=22,Name="Максим",Role=roles[1]},new Profile{Id=31,Name="Анна",Role=roles[2]}};
        }
        private Profile Find(int id){Trace.Call(this);var p=profiles.FirstOrDefault(x=>x.Id==id);Json.Require(p!=null,"Профиль не найден.");return p;}
        internal int RoleCode(int id){Trace.Call(this);return Find(id).Role.Id;}
        internal void RequireRole(int id,int role){Trace.Call(this);Json.Require(RoleCode(id)==role,"Это действие недоступно вашей роли.");}
        public string GetRoles(){Trace.Call(this);return Json.Encode(roles);}
        public string GetProfiles(int roleId)
        {
            Trace.Call(this);Json.Require(roles.Any(x=>x.Id==roleId),"Нет такой роли.");return Json.Encode(profiles.Where(x=>x.Role.Id==roleId).Select(x=>new{x.Id,x.Name}));
        }
        public string SelectProfile(int roleId,int profileId)
        {
            Trace.Call(this);var p=Find(profileId);Json.Require(p.Role.Id==roleId,"Профиль не относится к выбранной роли.");return Json.Encode(new{p.Id,p.Name,Role=p.Role.Name});
        }
        private Dictionary<int,string> Actions(int profileId)
        {
            int role=RoleCode(profileId);
            var a=new Dictionary<int,string>{{100,role==3?"Все объекты жилья":role==1?"Моё жильё":"Доступное жильё"},
                {101,"Открыть объект жилья по ID"},{200,"Мои сделки"},{201,"Открыть сделку по ID"}};
            if(role==1){a.Add(110,"Предложить жильё");a.Add(210,"Одобрить заявку");}
            if(role==2){a.Add(220,"Подать заявку на аренду");a.Add(231,"Оплатить договор (демо)");}
            if(role!=3){a.Add(230,"Подтвердить условия договора");a.Add(240,"Запросить расторжение");}
            if(role==3){a.Add(121,"Опубликовать жильё после проверки");a.Add(310,"Создать проект договора");a.Add(311,"Завершить оформление договора");
                a.Add(312,"Завершить расторжение и вернуть залог");a.Add(320,"Все документы платформы");a.Add(321,"Открыть документ по ID");}
            return a;
        }
        public string GetActions(int profileId){Trace.Call(this);return Json.Encode(Actions(profileId).Select(x=>new{Id=x.Key,Name=x.Value}));}
        public bool CheckAccess(int profileId,int actionId){Trace.Call(this);Json.Require(Actions(profileId).ContainsKey(actionId),"Действие недоступно вашей роли или неизвестно.");return true;}
    }
    public class HousingRepository
    {
        private readonly List<Housing> items=new List<Housing>();private readonly UserRepository users;
        public HousingRepository(UserRepository users)
        {
            this.users=users;
            items.Add(new Housing{Id=1,OwnerId=11,Address="Москва, Лесная, 10",MonthlyPrice=45000,Status="Доступно",
                Documents=new List<PropertyDocument>{new PropertyDocument{FileName="ownership.pdf",Kind="Право собственности"}},Photos=new List<Photo>{new Photo{FileName="flat-1.jpg"}}});
        }
        private Housing Find(int id){Trace.Call(this);var h=items.FirstOrDefault(x=>x.Id==id);Json.Require(h!=null,"Объект не найден.");return h;}
        public string GetList(int profileId)
        {
            Trace.Call(this);int role=users.RoleCode(profileId);IEnumerable<Housing> q=items;
            if(role==1)q=q.Where(x=>x.OwnerId==profileId);if(role==2)q=q.Where(x=>x.Status=="Доступно");return Json.Encode(q);
        }
        public string GetDetails(int profileId,int housingId)
        {
            Trace.Call(this);int role=users.RoleCode(profileId);var h=Find(housingId);
            Json.Require(role==3||(role==1&&h.OwnerId==profileId)||(role==2&&h.Status=="Доступно"),"Нет доступа к объекту.");return Json.Encode(h);
        }
        public string Place(string request)
        {
            Trace.Call(this);var a=Json.Read(request);int ownerId=Json.Id(a,"profileId");users.RequireRole(ownerId,1);
            string address=Json.Text(a,"address").Trim(),document=Json.Text(a,"document").Trim();decimal price=Json.Money(a,"price");
            Json.Require(address.Length>0&&price>0&&document.Length>0,"Укажите адрес, положительную цену и документ.");
            Json.Require(!items.Any(x=>String.Equals(x.Address,address,StringComparison.OrdinalIgnoreCase)),"Жильё с таким адресом уже есть.");
            var h=new Housing{Id=items.Count+1,OwnerId=ownerId,Address=address,MonthlyPrice=price};h.Documents.Add(new PropertyDocument{FileName=document,Kind="Право на размещение"});
            string photo=a.ContainsKey("photo")?Json.Text(a,"photo"):"";if(!String.IsNullOrWhiteSpace(photo))h.Photos.Add(new Photo{FileName=photo});items.Add(h);return Json.Encode(h);
        }
        public string Review(int agentId,int housingId){Trace.Call(this);users.RequireRole(agentId,3);var h=Find(housingId);h.Publish();return Json.Encode(h);}
        public void UpdateAvailability(int housingId,string status){Trace.Call(this);Find(housingId).ChangeAvailability(status);}
        // Вспомогательные операции остаются внутри платформы и не являются командами интерфейса.
        internal string GetApplicationData(int housingId)
        {
            Trace.Call(this);var h=Find(housingId);Json.Require(h.Status=="Доступно","Жильё уже недоступно.");return Json.Encode(new{h.Id,h.OwnerId,h.MonthlyPrice});
        }
        internal string GetDocumentData(int housingId)
        {
            Trace.Call(this);var h=Find(housingId);return Json.Encode(new{Key="housing/"+h.Id,Type="Документ объекта",Content=h.Documents[0]});
        }
        internal void SaveRegistration(int housingId,string registration)
        {
            Trace.Call(this);var d=Find(housingId).Documents[0];var a=Json.Read(registration);d.SedDocumentId=Json.Id(a,"DocumentId");d.Number=Json.Text(a,"Number");
        }
    }
    public class DealRepository
    {
        private readonly List<Deal> deals=new List<Deal>();private readonly HousingRepository housing;private readonly UserRepository users;
        public DealRepository(HousingRepository housing,UserRepository users){this.housing=housing;this.users=users;}
        private Deal Find(int profileId,int dealId)
        {
            Trace.Call(this);users.RoleCode(profileId);var d=deals.FirstOrDefault(x=>x.Id==dealId);Json.Require(d!=null,"Сделка не найдена.");
            Json.Require(d.OwnerId==profileId||d.TenantId==profileId||d.AgentId==profileId,"Нет доступа к чужой сделке.");return d;
        }
        private Deal AgentDeal(int agentId,int dealId)
        {
            users.RequireRole(agentId,3);var d=Find(agentId,dealId);Json.Require(d.AgentId==agentId,"Вы не закреплены за этой сделкой.");return d;
        }
        public string GetList(int profileId)
        {
            Trace.Call(this);users.RoleCode(profileId);return Json.Encode(deals.Where(d=>d.OwnerId==profileId||d.TenantId==profileId||d.AgentId==profileId));
        }
        public string GetDetails(int profileId,int dealId){Trace.Call(this);return Json.Encode(Find(profileId,dealId));}
        public string SubmitApplication(string request)
        {
            Trace.Call(this);var a=Json.Read(request);int tenantId=Json.Id(a,"profileId"),housingId=Json.Id(a,"id"),agentId=Json.Id(a,"agent");
            users.RequireRole(tenantId,2);users.RequireRole(agentId,3);var h=Json.Read(housing.GetApplicationData(housingId));decimal rent=Json.Money(a,"rent");
            Json.Require(rent>0,"Арендная плата должна быть положительной.");Json.Require(!deals.Any(d=>d.TenantId==tenantId&&d.HousingId==housingId&&d.Status!="Завершена"),"Ваша заявка уже существует.");
            var deal=new Deal{Id=deals.Count+1,HousingId=housingId,OwnerId=Json.Id(h,"OwnerId"),TenantId=tenantId,AgentId=agentId,MonthlyRent=rent};deals.Add(deal);return Json.Encode(deal);
        }
        public string ApproveApplication(int ownerId,int dealId)
        {
            Trace.Call(this);users.RequireRole(ownerId,1);var d=Find(ownerId,dealId);Json.Require(d.OwnerId==ownerId,"Требуется владелец жилья.");
            housing.GetApplicationData(d.HousingId);d.ApproveApplication();return Json.Encode(d);
        }
        public string CreateContractDraft(string request)
        {
            Trace.Call(this);var a=Json.Read(request);var d=AgentDeal(Json.Id(a,"profileId"),Json.Id(a,"id"));
            var start=Json.Date(a,"start");var end=Json.Date(a,"end");decimal deposit=Json.Money(a,"deposit");
            Json.Require(d.Status=="Одобрена"&&end>start&&deposit>=0,"Нужна одобренная заявка, корректные даты и залог.");
            housing.GetApplicationData(d.HousingId);housing.UpdateAvailability(d.HousingId,"Оформляется");d.CreateContractDraft(start,end,deposit);return Json.Encode(d);
        }
        public string ConfirmTerms(int profileId,int dealId){Trace.Call(this);var d=Find(profileId,dealId);d.ConfirmTerms(profileId);return Json.Encode(d);}
        public string GetPaymentData(int tenantId,int dealId)
        {
            Trace.Call(this);users.RequireRole(tenantId,2);var d=Find(tenantId,dealId);
            Json.Require(d.TenantId==tenantId&&d.Status=="Ожидает подтверждений","Оплатить может арендатор при оформлении договора.");
            Json.Require(d.Contract.OwnerConfirmed&&d.Contract.TenantConfirmed,"Обе стороны должны подтвердить условия.");
            Json.Require(d.Payment==null||d.Payment.Status!="Успех","Договор уже оплачен.");return Json.Encode(new{DealId=d.Id,Amount=d.Contract.MonthlyRent+d.Contract.Deposit});
        }
        public string RecordPayment(int dealId,string paymentResult)
        {
            Trace.Call(this);var a=Json.Read(paymentResult);var d=deals.FirstOrDefault(x=>x.Id==dealId);Json.Require(d!=null,"Сделка не найдена.");
            Json.Require(Json.Id(a,"DealId")==dealId,"Банк вернул другой ID сделки.");d.RecordPayment(Json.Text(a,"PaymentId"),Json.Money(a,"Amount"),Json.Text(a,"Status"));
            d.Payment.BankType=Json.Id(a,"BankType");return Json.Encode(d);
        }
        public string FinalizeContract(int agentId,int dealId)
        {
            Trace.Call(this);var d=AgentDeal(agentId,dealId);
            Json.Require(d.Status=="Ожидает подтверждений"&&d.Contract.OwnerConfirmed&&d.Contract.TenantConfirmed,"Нет подтверждений обеих сторон.");
            Json.Require(d.Payment!=null&&d.Payment.Status=="Успех","Арендатор ещё не оплатил договор.");
            housing.UpdateAvailability(d.HousingId,"Сдано");d.FinalizeContract();return Json.Encode(d);
        }
        public string RequestTermination(string request)
        {
            Trace.Call(this);var a=Json.Read(request);int id=Json.Id(a,"profileId");var d=Find(id,Json.Id(a,"id"));
            Json.Require(d.OwnerId==id||d.TenantId==id,"Запрос подаёт сторона договора.");d.RequestTermination(Json.Text(a,"reason"));return Json.Encode(d);
        }
        internal string GetRefundData(int agentId,int dealId,decimal amount)
        {
            Trace.Call(this);var d=AgentDeal(agentId,dealId);Json.Require(d.Status=="Расторжение запрошено","Нет запроса на расторжение.");
            Json.Require(amount>=0&&amount<=d.Contract.Deposit-d.Payment.Refunded,"Возврат должен быть в пределах оставшегося залога.");
            return Json.Encode(new{PaymentId=d.Payment.ExternalPaymentId,BankType=d.Payment.BankType,Amount=amount,DealId=d.Id});
        }
        public string CompleteTermination(int agentId,int dealId,string refundResult)
        {
            Trace.Call(this);var a=Json.Read(refundResult);decimal amount=Json.Money(a,"Amount");GetRefundData(agentId,dealId,amount);var d=AgentDeal(agentId,dealId);
            Json.Require(Json.Text(a,"PaymentId")==d.Payment.ExternalPaymentId,"Возврат относится к другому платежу.");if(!Json.Flag(a,"Success"))return Json.Encode(d);
            d.Payment.RecordRefund(amount);d.Terminate();housing.UpdateAvailability(d.HousingId,"Доступно");return Json.Encode(d);
        }
        internal string GetDocumentData(int dealId,string kind)
        {
            Trace.Call(this);var d=deals.FirstOrDefault(x=>x.Id==dealId);Json.Require(d!=null,"Сделка не найдена.");Document doc=kind=="contract"?(Document)d.Contract:d.Payment;
            Json.Require(doc!=null,"Документ ещё не создан.");return Json.Encode(new{Key=kind+"/"+dealId,Type=kind=="contract"?"Договор":"Оплата",Content=doc});
        }
        internal void SaveRegistration(int dealId,string kind,string registration)
        {
            Trace.Call(this);var d=deals.First(x=>x.Id==dealId);Document doc=kind=="contract"?(Document)d.Contract:d.Payment;
            var a=Json.Read(registration);doc.SedDocumentId=Json.Id(a,"DocumentId");doc.Number=Json.Text(a,"Number");
        }
    }
    public abstract class PaymentAdapter
    {
        // Настройка демонстрации не входит в публичные параметры банковских операций.
        internal bool DemoSuccess=true;
        public abstract string Pay(string paymentData);
        public abstract string Refund(string paymentId,decimal amount);
        protected string PayDemo(string data,int bankType,Dictionary<string,decimal> completed)
        {
            var a=Json.Read(data);decimal amount=Json.Money(a,"Amount");Json.Require(amount>0,"Сумма платежа должна быть положительной.");
            string id=(bankType==1?"SBER-":"VTB-")+Guid.NewGuid().ToString("N");if(DemoSuccess)completed.Add(id,amount);
            return Json.Encode(new{Success=DemoSuccess,PaymentId=id,DealId=Json.Id(a,"DealId"),Amount=amount,BankType=bankType,Status=DemoSuccess?"Успех":"Отказ"});
        }
        protected string RefundDemo(string paymentId,decimal amount,Dictionary<string,decimal> completed)
        {
            Json.Require(completed.ContainsKey(paymentId),"Банк не знает успешного исходного платежа.");Json.Require(amount>0&&amount<=completed[paymentId],"Некорректная сумма возврата.");
            if(DemoSuccess)completed[paymentId]-=amount;return Json.Encode(new{Success=DemoSuccess,PaymentId=paymentId,Amount=amount,Status=DemoSuccess?"Успех":"Отказ"});
        }
    }
    public class SberPaymentAdapter:PaymentAdapter
    {
        private readonly Dictionary<string,decimal> completed=new Dictionary<string,decimal>();
        public override string Pay(string paymentData){Trace.Call(this);return PayDemo(paymentData,1,completed);}
        public override string Refund(string paymentId,decimal amount){Trace.Call(this);return RefundDemo(paymentId,amount,completed);}
    }
    public class VTBPaymentAdapter:PaymentAdapter
    {
        private readonly Dictionary<string,decimal> completed=new Dictionary<string,decimal>();
        public override string Pay(string paymentData){Trace.Call(this);return PayDemo(paymentData,2,completed);}
        public override string Refund(string paymentId,decimal amount){Trace.Call(this);return RefundDemo(paymentId,amount,completed);}
    }
    public class PaymentAdapterFactory
    {
        private readonly PaymentAdapter sber=new SberPaymentAdapter();private readonly PaymentAdapter vtb=new VTBPaymentAdapter();
        public PaymentAdapter CreatePaymentAdapter(int paymentType)
        {
            Trace.Call(this);Json.Require(paymentType==1||paymentType==2,"ID банка: 1 — Сбер, 2 — ВТБ.");return paymentType==1?sber:vtb;
        }
    }
    // Имитация внешней СЭД. Внутренний документооборот не моделируется.
    public class ElectronicDocumentSystem
    {
        private readonly UserRepository users;private readonly List<Dictionary<string,object>> documents=new List<Dictionary<string,object>>();
        public ElectronicDocumentSystem(UserRepository users){this.users=users;}
        public string Register(string documentData)
        {
            Trace.Call(this);var a=Json.Read(documentData);string key=Json.Text(a,"Key");var d=documents.FirstOrDefault(x=>Json.Text(x,"Key")==key);
            if(d==null){int id=documents.Count+1;d=new Dictionary<string,object>{{"Id",id},{"Number","СЭД-"+id.ToString("D4")},{"Key",key}};documents.Add(d);}
            var content=(Dictionary<string,object>)a["Content"];content["Number"]=d["Number"];content["SedDocumentId"]=d["Id"];
            d["Type"]=Json.Text(a,"Type");d["Content"]=content;return Json.Encode(new{DocumentId=d["Id"],Number=d["Number"]});
        }
        public string GetList(int agentId)
        {
            Trace.Call(this);users.RequireRole(agentId,3);return Json.Encode(documents.Select(d=>new{Id=d["Id"],Number=d["Number"],Type=d["Type"]}));
        }
        public string Get(int documentId,int agentId)
        {
            Trace.Call(this);users.RequireRole(agentId,3);var d=documents.FirstOrDefault(x=>Json.Id(x,"Id")==documentId);Json.Require(d!=null,"Документ не найден.");return Json.Encode(d);
        }
    }
    // Единственная точка входа интерфейса. Объекты агрегатов здесь не используются.
    public class JiliByli
    {
        private readonly UserRepository users=new UserRepository();private readonly HousingRepository housing;private readonly DealRepository deals;
        private readonly PaymentAdapterFactory payments=new PaymentAdapterFactory();private readonly ElectronicDocumentSystem sed;private int selectedProfile;
        public JiliByli()
        {
            housing=new HousingRepository(users);deals=new DealRepository(housing,users);sed=new ElectronicDocumentSystem(users);
            housing.SaveRegistration(1,sed.Register(housing.GetDocumentData(1)));
        }
        public string GetRoles(){Trace.Call(this);return users.GetRoles();}
        public string GetProfiles(int roleId){Trace.Call(this);return users.GetProfiles(roleId);}
        public string SelectProfile(int roleId,int profileId)
        {
            Trace.Call(this);selectedProfile=0;string result=users.SelectProfile(roleId,profileId);selectedProfile=profileId;return result;
        }
        public string GetActions(int profileId){Trace.Call(this);CheckSession(profileId);return users.GetActions(profileId);}
        private void CheckSession(int id){Json.Require(id!=0&&id==selectedProfile,"Сначала выберите профиль.");}
        private void RegisterDealDocument(int id,string kind){deals.SaveRegistration(id,kind,sed.Register(deals.GetDocumentData(id,kind)));}
        public string Execute(int profileId,int actionId,string data)
        {
            Trace.Call(this);
            try
            {
                CheckSession(profileId);users.CheckAccess(profileId,actionId);var a=Json.Read(data);
                // Нельзя подменить текущего пользователя через содержимое команды.
                a["profileId"]=profileId;string request=Json.Encode(a),result,message="Готово";bool success=true;int id=a.ContainsKey("id")?Json.Id(a,"id"):0;
                switch(actionId)
                {
                    case 100:result=housing.GetList(profileId);break;
                    case 101:result=housing.GetDetails(profileId,id);break;
                    case 110:
                        var created=Json.Read(housing.Place(request));int housingId=Json.Id(created,"Id");
                        housing.SaveRegistration(housingId,sed.Register(housing.GetDocumentData(housingId)));
                        result=housing.GetDetails(profileId,housingId);message="Жильё сохранено и ожидает проверки агента.";break;
                    case 121:result=housing.Review(profileId,id);break;
                    case 200:result=deals.GetList(profileId);break;
                    case 201:result=deals.GetDetails(profileId,id);break;
                    case 210:result=deals.ApproveApplication(profileId,id);break;
                    case 220:result=deals.SubmitApplication(request);break;
                    case 230:deals.ConfirmTerms(profileId,id);RegisterDealDocument(id,"contract");result=deals.GetDetails(profileId,id);break;
                    case 231:
                        string paymentData=deals.GetPaymentData(profileId,id);var adapter=payments.CreatePaymentAdapter(Json.Id(a,"bank"));adapter.DemoSuccess=Json.Text(a,"success")=="1";
                        string paymentResult=adapter.Pay(paymentData);success=Json.Flag(Json.Read(paymentResult),"Success");
                        deals.RecordPayment(id,paymentResult);RegisterDealDocument(id,"payment");result=deals.GetDetails(profileId,id);
                        message=success?"Оплата записана. Агент может завершить оформление.":"Банк отклонил оплату. Можно повторить попытку.";break;
                    case 240:result=deals.RequestTermination(request);break;
                    case 310:deals.CreateContractDraft(request);RegisterDealDocument(id,"contract");result=deals.GetDetails(profileId,id);break;
                    case 311:deals.FinalizeContract(profileId,id);RegisterDealDocument(id,"contract");result=deals.GetDetails(profileId,id);break;
                    case 312:
                        decimal amount=Json.Money(a,"refund");var refundData=Json.Read(deals.GetRefundData(profileId,id,amount));string refundResult;
                        if(amount==0)refundResult=Json.Encode(new{Success=true,PaymentId=Json.Text(refundData,"PaymentId"),Amount=0m});
                        else{var refundAdapter=payments.CreatePaymentAdapter(Json.Id(refundData,"BankType"));refundAdapter.DemoSuccess=Json.Text(a,"success")=="1";
                            refundResult=refundAdapter.Refund(Json.Text(refundData,"PaymentId"),amount);}
                        success=Json.Flag(Json.Read(refundResult),"Success");result=deals.CompleteTermination(profileId,id,refundResult);
                        if(success){RegisterDealDocument(id,"payment");RegisterDealDocument(id,"contract");result=deals.GetDetails(profileId,id);}
                        message=success?"Сделка завершена, жильё снова доступно.":"Банк отклонил возврат. Сделка остаётся открытой.";break;
                    case 320:result=sed.GetList(profileId);break;
                    case 321:result=sed.Get(id,profileId);break;
                    default:throw new InvalidOperationException("Неизвестный ID действия.");
                }
                if(result=="[]")message="Список пуст.";
                return Json.Encode(new{Success=success,Message=message,Data=new JavaScriptSerializer().DeserializeObject(result)});
            }
            catch(Exception e){return Json.Encode(new{Success=false,Message=e.Message});}
        }
    }
}
