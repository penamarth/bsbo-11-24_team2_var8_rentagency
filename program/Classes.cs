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
            return new JavaScriptSerializer().Serialize(ToValue(value));
        }
        // Перечисления остаются типизированными в модели, интерфейс получает русские названия.
        private static object ToValue(object value)
        {
            if(value==null)return null;
            if(value is HousingStatus)return StateNames.Housing((HousingStatus)value);
            if(value is DealStatus)return StateNames.Deal((DealStatus)value);
            if(value is DateTime)return ((DateTime)value).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
            if(value is string||value is decimal||value.GetType().IsPrimitive)return value;
            var dictionary=value as System.Collections.IDictionary;
            if(dictionary!=null)
            {
                var result=new Dictionary<string,object>();
                foreach(System.Collections.DictionaryEntry item in dictionary)result[Convert.ToString(item.Key,CultureInfo.InvariantCulture)]=ToValue(item.Value);
                return result;
            }
            var sequence=value as System.Collections.IEnumerable;
            if(sequence!=null){var result=new List<object>();foreach(var item in sequence)result.Add(ToValue(item));return result;}
            var fields=new Dictionary<string,object>();
            foreach(var field in value.GetType().GetFields(System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Instance))fields[field.Name]=ToValue(field.GetValue(value));
            foreach(var property in value.GetType().GetProperties(System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Instance))
                if(property.CanRead&&property.GetIndexParameters().Length==0)fields[property.Name]=ToValue(property.GetValue(value,null));
            return fields;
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
        internal static decimal Money(Dictionary<string,object> d,string key)
        {
            decimal amount=Decimal.Parse(Text(d,key),CultureInfo.InvariantCulture);
            Require(Decimal.Round(amount,2)==amount,"Сумма должна задаваться с точностью до копеек: "+key);return amount;
        }
        internal static bool Flag(Dictionary<string,object> d,string key){return Convert.ToBoolean(d[key],CultureInfo.InvariantCulture);}
        internal static DateTime Date(Dictionary<string,object> d,string key){return DateTime.ParseExact(Text(d,key),"yyyy-MM-dd",CultureInfo.InvariantCulture);}
        internal static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    }
    public enum HousingStatus { UnderReview, Available, InProgress, Rented }
    public enum DealStatus { Application, Approved, AwaitingConfirmations, Active, TerminationRequested, Completed }
    internal static class StateNames
    {
        internal static string Housing(HousingStatus status)
        {
            switch(status)
            {
                case HousingStatus.UnderReview:return "На проверке";
                case HousingStatus.Available:return "Доступно";
                case HousingStatus.InProgress:return "Оформляется";
                case HousingStatus.Rented:return "Сдано";
                default:throw new InvalidOperationException("Неизвестное состояние жилья.");
            }
        }
        internal static string Deal(DealStatus status)
        {
            switch(status)
            {
                case DealStatus.Application:return "Заявка";
                case DealStatus.Approved:return "Одобрена";
                case DealStatus.AwaitingConfirmations:return "Ожидает подтверждений";
                case DealStatus.Active:return "Действует";
                case DealStatus.TerminationRequested:return "Расторжение запрошено";
                case DealStatus.Completed:return "Завершена";
                default:throw new InvalidOperationException("Неизвестное состояние сделки.");
            }
        }
    }
    public class StatusChangedEvent
    {
        public string EntityType;
        public int EntityId;
        public string PreviousStatus;
        public string NewStatus;
        public int OwnerId;
        public int? TenantId;
        public int? AgentId;
    }
    public interface IStatusObserver
    {
        void OnStatusChanged(StatusChangedEvent e);
    }
    // Учебная внешняя система. Отправку видно в консоли; сетевых запросов нет.
    public class NotificationService
    {
        public void Send(int profileId,string message)
        {
            Trace.Call(this);
            Json.Require(profileId>0&&!String.IsNullOrWhiteSpace(message),"Некорректное уведомление.");
            Console.WriteLine("  УВЕДОМЛЕНИЕ → профиль ID "+profileId+": "+message);
        }
    }
    public class NotificationObserver:IStatusObserver
    {
        private readonly NotificationService service;
        public NotificationObserver(NotificationService service)
        {
            Json.Require(service!=null,"Не указан сервис уведомлений.");this.service=service;
        }
        public void OnStatusChanged(StatusChangedEvent e)
        {
            Trace.Call(this);Json.Require(e!=null,"Не указаны данные события.");
            string message=BuildMessage(e);
            foreach(int recipient in GetRecipients(e))service.Send(recipient,message);
        }
        private string BuildMessage(StatusChangedEvent e)
        {
            Trace.Call(this);
            if(String.IsNullOrEmpty(e.PreviousStatus))return e.EntityType+" #"+e.EntityId+": создано, состояние «"+e.NewStatus+"».";
            return e.EntityType+" #"+e.EntityId+": «"+e.PreviousStatus+"» → «"+e.NewStatus+"».";
        }
        private List<int> GetRecipients(StatusChangedEvent e)
        {
            Trace.Call(this);var ids=new List<int>();
            if(e.EntityType=="Жильё")
            {
                // Оформление и сдача также отражаются событием сделки; дубли не отправляем.
                if(e.NewStatus==StateNames.Housing(HousingStatus.UnderReview)||
                    e.NewStatus==StateNames.Housing(HousingStatus.Available))ids.Add(e.OwnerId);
            }
            else if(e.EntityType=="Сделка")
            {
                if(e.NewStatus==StateNames.Deal(DealStatus.Application))
                {ids.Add(e.OwnerId);if(e.AgentId.HasValue)ids.Add(e.AgentId.Value);}
                else if(e.NewStatus==StateNames.Deal(DealStatus.Approved))
                {if(e.TenantId.HasValue)ids.Add(e.TenantId.Value);if(e.AgentId.HasValue)ids.Add(e.AgentId.Value);}
                else
                {
                    ids.Add(e.OwnerId);if(e.TenantId.HasValue)ids.Add(e.TenantId.Value);
                    if(e.NewStatus==StateNames.Deal(DealStatus.TerminationRequested)&&e.AgentId.HasValue)ids.Add(e.AgentId.Value);
                }
            }
            return ids.Where(id=>id>0).Distinct().ToList();
        }
    }
    public class Role {public int Id;public string Name;}
    public class Profile {public int Id;public string Name;public Role Role;}
    public abstract class Document {public string Number;public string FileName;public int? SedDocumentId;}
    public class PropertyDocument:Document {public string Kind;}
    public class Photo {public string FileName;}
    public class Housing
    {
        public int Id;public int OwnerId;public string Address;public decimal MonthlyPrice;
        private HousingStatus status=HousingStatus.UnderReview;
        public HousingStatus Status {get{return status;}}
        private readonly List<IStatusObserver> observers=new List<IStatusObserver>();
        public List<PropertyDocument> Documents=new List<PropertyDocument>();public List<Photo> Photos=new List<Photo>();
        public void Subscribe(IStatusObserver observer)
        {Trace.Call(this);Json.Require(observer!=null,"Не указан наблюдатель.");if(!observers.Contains(observer))observers.Add(observer);}
        public void Unsubscribe(IStatusObserver observer){Trace.Call(this);observers.Remove(observer);}
        private void NotifyObservers(StatusChangedEvent e)
        {Trace.Call(this);foreach(var observer in observers.ToArray())observer.OnStatusChanged(e);}
        private StatusChangedEvent Event(string previous)
        {return new StatusChangedEvent{EntityType="Жильё",EntityId=Id,PreviousStatus=previous,NewStatus=StateNames.Housing(status),OwnerId=OwnerId};}
        internal void AnnounceCreated(){Trace.Call(this);NotifyObservers(Event(null));}
        public void Publish()
        {
            Trace.Call(this);Json.Require(status==HousingStatus.UnderReview,"Жильё не ожидает публикации.");
            string previous=StateNames.Housing(status);status=HousingStatus.Available;NotifyObservers(Event(previous));
        }
        public void ChangeAvailability(HousingStatus next)
        {
            Trace.Call(this);
            bool allowed=(status==HousingStatus.Available&&next==HousingStatus.InProgress)||
                (status==HousingStatus.InProgress&&next==HousingStatus.Rented)||(status==HousingStatus.Rented&&next==HousingStatus.Available);
            Json.Require(allowed,"Недопустимый переход жилья: "+StateNames.Housing(status)+" → "+StateNames.Housing(next));
            string previous=StateNames.Housing(status);status=next;NotifyObservers(Event(previous));
        }
    }
    public class Contract:Document
    {
        public DateTime StartDate;public DateTime EndDate;public decimal MonthlyRent;public decimal Deposit;
        public int Revision=1;public bool OwnerConfirmed;public bool TenantConfirmed;
    }
    // Документ-результат: банковские переводы выполняет внешняя система.
    public class PaymentDocument:Document
    {
        public int Id;public int DealId;public string ExternalPaymentId;public int BankType;
        public decimal Amount;public string Status="Не проведена";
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
    }

    public class Deal
    {
        public int Id;public int HousingId;public int OwnerId;public int TenantId;public int AgentId;
        public decimal MonthlyRent;public string TerminationReason;public Contract Contract;public PaymentDocument Payment;
        private DealStatus status=DealStatus.Application;
        public DealStatus Status {get{return status;}}
        private readonly List<IStatusObserver> observers=new List<IStatusObserver>();
        public void Subscribe(IStatusObserver observer)
        {Trace.Call(this);Json.Require(observer!=null,"Не указан наблюдатель.");if(!observers.Contains(observer))observers.Add(observer);}
        public void Unsubscribe(IStatusObserver observer){Trace.Call(this);observers.Remove(observer);}
        private void NotifyObservers(StatusChangedEvent e)
        {Trace.Call(this);foreach(var observer in observers.ToArray())observer.OnStatusChanged(e);}
        private StatusChangedEvent Event(string previous)
        {return new StatusChangedEvent{EntityType="Сделка",EntityId=Id,PreviousStatus=previous,NewStatus=StateNames.Deal(status),OwnerId=OwnerId,TenantId=TenantId,AgentId=AgentId};}
        internal void AnnounceCreated(){Trace.Call(this);NotifyObservers(Event(null));}
        private void ChangeStatus(DealStatus next)
        {string previous=StateNames.Deal(status);status=next;NotifyObservers(Event(previous));}
        public void ApproveApplication(){Trace.Call(this);Json.Require(Status==DealStatus.Application,"Одобрить можно только новую заявку.");ChangeStatus(DealStatus.Approved);}
        public void CreateContractDraft(DateTime start,DateTime end,decimal deposit)
        {
            Trace.Call(this);Json.Require(Status==DealStatus.Approved,"Нужна одобренная заявка.");Json.Require(end>start&&deposit>=0,"Проверьте даты и залог.");
            Contract=new Contract{FileName="contract-"+Id+".pdf",StartDate=start,EndDate=end,MonthlyRent=MonthlyRent,Deposit=deposit};ChangeStatus(DealStatus.AwaitingConfirmations);
        }
        public void ConfirmTerms(int profileId)
        {
            Trace.Call(this);Json.Require(Status==DealStatus.AwaitingConfirmations,"Подтверждение сейчас недоступно.");
            if(profileId==OwnerId)Contract.OwnerConfirmed=true;else if(profileId==TenantId)Contract.TenantConfirmed=true;
            else throw new InvalidOperationException("Подтверждать условия могут только стороны.");
        }
        public void RecordPayment(string paymentId,decimal amount,string status)
        {
            Trace.Call(this);Json.Require(Status==DealStatus.AwaitingConfirmations&&Contract.OwnerConfirmed&&Contract.TenantConfirmed,"Требуются подтверждения обеих сторон.");
            Json.Require(amount==Contract.MonthlyRent+Contract.Deposit,"Сумма ответа банка не совпадает с условиями договора.");
            if(Payment!=null&&Payment.Status=="Успех")
            {Json.Require(Payment.ExternalPaymentId==paymentId&&Payment.Amount==amount&&status=="Успех","Оплата уже выполнена.");return;}
            if(Payment==null)Payment=new PaymentDocument{Id=Id,DealId=Id};Payment.SetResult(paymentId,amount,status);
        }
        public void FinalizeContract()
        {
            Trace.Call(this);Json.Require(Status==DealStatus.AwaitingConfirmations,"Завершение оформления сейчас недоступно.");
            Json.Require(Contract.OwnerConfirmed&&Contract.TenantConfirmed,"Нет подтверждений обеих сторон.");
            Json.Require(Payment!=null&&Payment.Status=="Успех","Арендатор ещё не оплатил договор.");ChangeStatus(DealStatus.Active);
        }
        public void RequestTermination(string reason)
        {
            Trace.Call(this);Json.Require(Status==DealStatus.Active,"Расторжение доступно только для действующей сделки.");
            Json.Require(!String.IsNullOrWhiteSpace(reason),"Укажите причину.");TerminationReason=reason;ChangeStatus(DealStatus.TerminationRequested);
        }
        public void Terminate(){Trace.Call(this);Json.Require(Status==DealStatus.TerminationRequested,"Нет запроса на расторжение.");ChangeStatus(DealStatus.Completed);}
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
            Trace.Call(this);
            int role=RoleCode(profileId);
            var a=new Dictionary<int,string>{{100,role==3?"Все объекты жилья":role==1?"Моё жильё":"Доступное жильё"},
                {101,"Открыть объект жилья по ID"},{200,"Мои сделки"},{201,"Открыть сделку по ID"}};
            if(role==1){a.Add(110,"Предложить жильё");a.Add(210,"Одобрить заявку");}
            if(role==2){a.Add(220,"Подать заявку на аренду");a.Add(231,"Оплатить договор (демо)");}
            if(role!=3){a.Add(230,"Подтвердить условия договора");a.Add(240,"Запросить расторжение");}
            if(role==3){a.Add(121,"Опубликовать жильё после проверки");a.Add(310,"Создать проект договора");a.Add(311,"Завершить оформление договора");
                a.Add(312,"Завершить расторжение");a.Add(320,"Все документы платформы");a.Add(321,"Открыть документ по ID");}
            return a;
        }
        public string GetActions(int profileId){Trace.Call(this);return Json.Encode(Actions(profileId).Select(x=>new{Id=x.Key,Name=x.Value}));}
        public bool CheckAccess(int profileId,int actionId){Trace.Call(this);Json.Require(Actions(profileId).ContainsKey(actionId),"Действие недоступно вашей роли или неизвестно.");return true;}
    }
    // Цепочка обязанностей: каждый обработчик проверяет свою часть и передаёт дальше.
    public abstract class HousingCheckHandler
    {
        private HousingCheckHandler next;
        public HousingCheckHandler SetNext(HousingCheckHandler handler){Trace.Call(this);next=handler;return handler;}
        public void Handle(Housing housing){Trace.Call(this);Check(housing);if(next!=null)next.Handle(housing);}
        protected abstract void Check(Housing housing);
    }
    public class HousingDataCheckHandler:HousingCheckHandler
    {
        protected override void Check(Housing h){Trace.Call(this);Json.Require(!String.IsNullOrWhiteSpace(h.Address)&&h.MonthlyPrice>0,"Некорректные данные жилья.");}
    }
    public class HousingDocumentsCheckHandler:HousingCheckHandler
    {
        protected override void Check(Housing h){Trace.Call(this);Json.Require(h.Documents.Count>0&&h.Documents.All(d=>!String.IsNullOrWhiteSpace(d.FileName)),"Не приложены документы жилья.");}
    }
    public class HousingPhotosCheckHandler:HousingCheckHandler
    {
        protected override void Check(Housing h){Trace.Call(this);Json.Require(h.Photos.Count>0&&h.Photos.All(p=>!String.IsNullOrWhiteSpace(p.FileName)),"Не приложены фотографии жилья.");}
    }
    public class HousingRepository
    {
        private readonly List<Housing> items=new List<Housing>();private readonly UserRepository users;private readonly IStatusObserver observer;
        public HousingRepository(UserRepository users,IStatusObserver observer)
        {
            this.users=users;this.observer=observer;
            var seed=new Housing{Id=1,OwnerId=11,Address="Москва, Лесная, 10",MonthlyPrice=45000,
                Documents=new List<PropertyDocument>{new PropertyDocument{FileName="ownership.pdf",Kind="Право собственности"}},Photos=new List<Photo>{new Photo{FileName="flat-1.jpg"}}};
            seed.Publish();seed.Subscribe(observer);items.Add(seed);
        }
        private Housing Find(int id){Trace.Call(this);var h=items.FirstOrDefault(x=>x.Id==id);Json.Require(h!=null,"Объект не найден.");return h;}
        public string GetList(int profileId)
        {
            Trace.Call(this);int role=users.RoleCode(profileId);IEnumerable<Housing> q=items;
            if(role==1)q=q.Where(x=>x.OwnerId==profileId);if(role==2)q=q.Where(x=>x.Status==HousingStatus.Available);return Json.Encode(q);
        }
        public string GetDetails(int profileId,int housingId)
        {
            Trace.Call(this);int role=users.RoleCode(profileId);var h=Find(housingId);
            Json.Require(role==3||(role==1&&h.OwnerId==profileId)||(role==2&&h.Status==HousingStatus.Available),"Нет доступа к объекту.");return Json.Encode(h);
        }
        public string Place(string request)
        {
            Trace.Call(this);var a=Json.Read(request);int ownerId=Json.Id(a,"profileId");users.RequireRole(ownerId,1);
            string address=Json.Text(a,"address").Trim(),document=Json.Text(a,"document").Trim();decimal price=Json.Money(a,"price");
            Json.Require(address.Length>0&&price>0&&document.Length>0,"Укажите адрес, положительную цену и документ.");
            Json.Require(!items.Any(x=>String.Equals(x.Address,address,StringComparison.OrdinalIgnoreCase)),"Жильё с таким адресом уже есть.");
            var h=new Housing{Id=items.Count+1,OwnerId=ownerId,Address=address,MonthlyPrice=price};h.Documents.Add(new PropertyDocument{FileName=document,Kind="Право на размещение"});
            string photo=a.ContainsKey("photo")?Json.Text(a,"photo"):"";if(!String.IsNullOrWhiteSpace(photo))h.Photos.Add(new Photo{FileName=photo});h.Subscribe(observer);items.Add(h);h.AnnounceCreated();return Json.Encode(h);
        }
        public string Review(int agentId,int housingId,HousingCheckHandler checks){Trace.Call(this);users.RequireRole(agentId,3);var h=Find(housingId);checks.Handle(h);h.Publish();return Json.Encode(h);}
        public void UpdateAvailability(int housingId,HousingStatus status){Trace.Call(this);Find(housingId).ChangeAvailability(status);}
        internal void RequireAvailability(int housingId,HousingStatus expected)
        {Trace.Call(this);Json.Require(Find(housingId).Status==expected,"Жильё находится в неподходящем состоянии.");}
        // Вспомогательные операции остаются внутри платформы и не являются командами интерфейса.
        internal string GetApplicationData(int housingId)
        {
            Trace.Call(this);var h=Find(housingId);Json.Require(h.Status==HousingStatus.Available,"Жильё уже недоступно.");return Json.Encode(new{h.Id,h.OwnerId,h.MonthlyPrice});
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
        private readonly List<Deal> deals=new List<Deal>();private readonly HousingRepository housing;private readonly UserRepository users;private readonly IStatusObserver observer;
        public DealRepository(HousingRepository housing,UserRepository users,IStatusObserver observer){this.housing=housing;this.users=users;this.observer=observer;}
        private Deal Find(int profileId,int dealId)
        {
            Trace.Call(this);users.RoleCode(profileId);var d=deals.FirstOrDefault(x=>x.Id==dealId);Json.Require(d!=null,"Сделка не найдена.");
            Json.Require(d.OwnerId==profileId||d.TenantId==profileId||d.AgentId==profileId,"Нет доступа к чужой сделке.");return d;
        }
        private Deal AgentDeal(int agentId,int dealId)
        {
            Trace.Call(this);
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
            Json.Require(rent>0,"Арендная плата должна быть положительной.");Json.Require(!deals.Any(d=>d.TenantId==tenantId&&d.HousingId==housingId&&d.Status!=DealStatus.Completed),"Ваша заявка уже существует.");
            var deal=new Deal{Id=deals.Count+1,HousingId=housingId,OwnerId=Json.Id(h,"OwnerId"),TenantId=tenantId,AgentId=agentId,MonthlyRent=rent};deal.Subscribe(observer);deals.Add(deal);deal.AnnounceCreated();return Json.Encode(deal);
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
            Json.Require(d.Status==DealStatus.Approved&&end>start&&deposit>=0,"Нужна одобренная заявка, корректные даты и залог.");
            housing.GetApplicationData(d.HousingId);housing.UpdateAvailability(d.HousingId,HousingStatus.InProgress);d.CreateContractDraft(start,end,deposit);return Json.Encode(d);
        }
        public string ConfirmTerms(int profileId,int dealId){Trace.Call(this);var d=Find(profileId,dealId);d.ConfirmTerms(profileId);return Json.Encode(d);}
        public string GetPaymentData(int tenantId,int dealId)
        {
            Trace.Call(this);users.RequireRole(tenantId,2);var d=Find(tenantId,dealId);
            Json.Require(d.TenantId==tenantId&&d.Status==DealStatus.AwaitingConfirmations,"Оплатить может арендатор при оформлении договора.");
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
            Json.Require(d.Status==DealStatus.AwaitingConfirmations&&d.Contract.OwnerConfirmed&&d.Contract.TenantConfirmed,"Нет подтверждений обеих сторон.");
            Json.Require(d.Payment!=null&&d.Payment.Status=="Успех","Арендатор ещё не оплатил договор.");
            housing.UpdateAvailability(d.HousingId,HousingStatus.Rented);d.FinalizeContract();return Json.Encode(d);
        }
        public string RequestTermination(string request)
        {
            Trace.Call(this);var a=Json.Read(request);int id=Json.Id(a,"profileId");var d=Find(id,Json.Id(a,"id"));
            Json.Require(d.OwnerId==id||d.TenantId==id,"Запрос подаёт сторона договора.");d.RequestTermination(Json.Text(a,"reason"));return Json.Encode(d);
        }
        public string CompleteTermination(int agentId,int dealId)
        {
            Trace.Call(this);var d=AgentDeal(agentId,dealId);
            Json.Require(d.Status==DealStatus.TerminationRequested,"Нет запроса на расторжение.");
            housing.RequireAvailability(d.HousingId,HousingStatus.Rented);d.Terminate();housing.UpdateAvailability(d.HousingId,HousingStatus.Available);return Json.Encode(d);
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
    // Два учебных внешних API с разными методами, единицами суммы и ответами.
    public class SberBankApiDemo
    {
        public string CreatePayment(int dealId,long amountInKopecks)
        {
            Trace.Call(this);Json.Require(dealId>0&&amountInKopecks>0,"Банк: неверные данные оплаты.");
            return Json.Encode(new{operation="SBER-"+Guid.NewGuid().ToString("N"),deal=dealId,kopecks=amountInKopecks,code="APPROVED"});
        }
    }
    public class VtbBankApiDemo
    {
        public string ExecuteTransfer(string reference,decimal amount)
        {
            Trace.Call(this);int id;
            Json.Require(Int32.TryParse(reference,out id)&&id>0&&amount>0,"Банк: неверные данные перевода.");
            return Json.Encode(new{transferKey="VTB-"+Guid.NewGuid().ToString("N"),reference=reference,sum=amount,state="DONE"});
        }
    }
    public abstract class PaymentAdapter
    {
        public abstract string Pay(string paymentData);
        protected void CheckAmount(decimal amount)
        {Trace.Call(this);Json.Require(amount>0&&Decimal.Round(amount,2)==amount,"Сумма должна быть положительной с точностью до копеек.");}
    }
    public class SberPaymentAdapter:PaymentAdapter
    {
        private readonly SberBankApiDemo api=new SberBankApiDemo();
        public override string Pay(string paymentData)
        {
            Trace.Call(this);var request=Json.Read(paymentData);decimal amount=Json.Money(request,"Amount");CheckAmount(amount);
            long kopecks=Decimal.ToInt64(amount*100m);
            var response=Json.Read(api.CreatePayment(Json.Id(request,"DealId"),kopecks));
            bool success=Json.Text(response,"code")=="APPROVED";
            return Json.Encode(new{Success=success,PaymentId=Json.Text(response,"operation"),DealId=Json.Id(response,"deal"),
                Amount=Json.Money(response,"kopecks")/100m,BankType=1,Status=success?"Успех":"Отказ"});
        }
    }
    public class VTBPaymentAdapter:PaymentAdapter
    {
        private readonly VtbBankApiDemo api=new VtbBankApiDemo();
        public override string Pay(string paymentData)
        {
            Trace.Call(this);var request=Json.Read(paymentData);decimal amount=Json.Money(request,"Amount");CheckAmount(amount);
            var response=Json.Read(api.ExecuteTransfer(Json.Id(request,"DealId").ToString(CultureInfo.InvariantCulture),amount));
            bool success=Json.Text(response,"state")=="DONE";
            return Json.Encode(new{Success=success,PaymentId=Json.Text(response,"transferKey"),DealId=Int32.Parse(Json.Text(response,"reference"),CultureInfo.InvariantCulture),
                Amount=Json.Money(response,"sum"),BankType=2,Status=success?"Успех":"Отказ"});
        }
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
        private readonly HousingCheckHandler checks=new HousingDataCheckHandler();
        private readonly PaymentAdapterFactory payments=new PaymentAdapterFactory();private readonly ElectronicDocumentSystem sed;private int selectedProfile;
        public JiliByli()
        {
            Trace.Call(this,".ctor");checks.SetNext(new HousingDocumentsCheckHandler()).SetNext(new HousingPhotosCheckHandler());
            var observer=new NotificationObserver(new NotificationService());
            housing=new HousingRepository(users,observer);deals=new DealRepository(housing,users,observer);sed=new ElectronicDocumentSystem(users);
            housing.SaveRegistration(1,sed.Register(housing.GetDocumentData(1)));
        }
        public string GetRoles(){Trace.Call(this);return users.GetRoles();}
        public string GetProfiles(int roleId){Trace.Call(this);return users.GetProfiles(roleId);}
        public string SelectProfile(int roleId,int profileId)
        {
            Trace.Call(this);selectedProfile=0;string result=users.SelectProfile(roleId,profileId);selectedProfile=profileId;return result;
        }
        public string GetActions(int profileId){Trace.Call(this);CheckSession(profileId);return users.GetActions(profileId);}
        private void CheckSession(int id){Trace.Call(this);Json.Require(id!=0&&id==selectedProfile,"Сначала выберите профиль.");}
        private void RegisterDealDocument(int id,string kind){Trace.Call(this);deals.SaveRegistration(id,kind,sed.Register(deals.GetDocumentData(id,kind)));}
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
                    case 121:result=housing.Review(profileId,id,checks);break;
                    case 200:result=deals.GetList(profileId);break;
                    case 201:result=deals.GetDetails(profileId,id);break;
                    case 210:result=deals.ApproveApplication(profileId,id);break;
                    case 220:result=deals.SubmitApplication(request);break;
                    case 230:deals.ConfirmTerms(profileId,id);RegisterDealDocument(id,"contract");result=deals.GetDetails(profileId,id);break;
                    case 231:
                        string paymentData=deals.GetPaymentData(profileId,id);var adapter=payments.CreatePaymentAdapter(Json.Id(a,"bank"));
                        string paymentResult=adapter.Pay(paymentData);success=Json.Flag(Json.Read(paymentResult),"Success");
                        deals.RecordPayment(id,paymentResult);RegisterDealDocument(id,"payment");result=deals.GetDetails(profileId,id);
                        message=success?"Оплата записана. Агент может завершить оформление.":"Банк отклонил оплату. Можно повторить попытку.";break;
                    case 240:result=deals.RequestTermination(request);break;
                    case 310:deals.CreateContractDraft(request);RegisterDealDocument(id,"contract");result=deals.GetDetails(profileId,id);break;
                    case 311:deals.FinalizeContract(profileId,id);RegisterDealDocument(id,"contract");result=deals.GetDetails(profileId,id);break;
                    case 312:
                        deals.CompleteTermination(profileId,id);RegisterDealDocument(id,"contract");result=deals.GetDetails(profileId,id);
                        message="Сделка завершена, жильё снова доступно. Обращение в банк не выполняется.";break;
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
