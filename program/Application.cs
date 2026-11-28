using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace JilliBilliApp
{
    public sealed class HousingStorage
    {
        private readonly List<Housing> items;
        public List<Housing> Items
        {
            get
            {
                ExecutionTrace.Add("HousingStorage");
                return items;
            }
        }
        public HousingStorage(List<Housing> items) { this.items = items; }

        public Housing Get(int id)
        {
            ExecutionTrace.Add("HousingStorage");
            Housing item = Items.FirstOrDefault(x => x.Id == id);
            if (item == null) throw new InvalidOperationException("Жильё с этим ID не найдено.");
            return item;
        }

        public Housing Add(int ownerId, string address, int rooms, decimal price,
            string photo, string document)
        {
            ExecutionTrace.Add("HousingStorage");
            Housing item = new Housing {
                Id = Items.Count == 0 ? 1 : Items.Max(x => x.Id) + 1,
                OwnerId = ownerId, Address = address, Rooms = rooms,
                MonthlyPrice = price, Status = HousingStatus.Review
            };
            item.Photos.Add(new Photo { FileName = photo });
            item.Documents.Add(new PropertyDocument { Kind = "Право собственности", FileName = document });
            Items.Add(item);
            return item;
        }
    }

    public sealed class DealStorage
    {
        public List<Documentation> Items { get; private set; }
        public DealStorage(List<Documentation> items) { Items = items; }
        public IEnumerable<Documentation> All()
        {
            ExecutionTrace.Add("DealStorage");
            return Items;
        }
        public string NextId()
        {
            ExecutionTrace.Add("DealStorage");
            return (Items.Count == 0 ? 1 : Items.Max(x => int.Parse(x.Id)) + 1).ToString();
        }
        public void Save(Documentation item)
        {
            ExecutionTrace.Add("DealStorage");
            int index = Items.FindIndex(x => x.Id == item.Id);
            if (index < 0) Items.Add(item); else Items[index] = item;
        }
        public Documentation Get(string id)
        {
            ExecutionTrace.Add("DealStorage");
            Documentation item = Items.FirstOrDefault(x => x.Id == id);
            if (item == null) throw new InvalidOperationException("Документ не найден.");
            ExecutionTrace.Add("Documentation");
            return item;
        }
    }

    public sealed class DemoState
    {
        public List<Housing> Housing { get; set; }
        public List<Documentation> ExternalDocuments { get; set; }
        public DemoState()
        {
            Housing = new List<Housing>();
            ExternalDocuments = new List<Documentation>();
        }
    }

    // Один файл сохраняет снимок учебной демонстрации, включая состояние имитатора.
    public sealed class JsonStateStore
    {
        private readonly string path;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        public JsonStateStore(string path) { this.path = path; }

        public DemoState Load()
        {
            ExecutionTrace.Add("JsonStateStore");
            if (!File.Exists(path)) return new DemoState();
            DemoState state = json.Deserialize<DemoState>(File.ReadAllText(path, Encoding.UTF8));
            if (state == null || state.Housing == null || state.ExternalDocuments == null)
                throw new InvalidDataException("Повреждён файл данных.");
            foreach (Documentation item in state.ExternalDocuments)
            {
                // JavaScriptSerializer читает даты как UTC. Поля расписания используют местное время.
                item.Slot = LocalTime(item.Slot);
                item.StartDate = LocalTime(item.StartDate);
                item.EndDate = LocalTime(item.EndDate);
                item.EffectiveDate = LocalTime(item.EffectiveDate);
                if (item.Decisions == null) item.Decisions = new List<PartyDecision>();
                // Старые подтверждения сохраняются как исторические записи без выдуманной даты.
                if (item.TenantConfirmed && !item.Decisions.Any(x => x.UserId == item.TenantId && x.Revision == item.Revision))
                    item.Decisions.Add(new PartyDecision { UserId = item.TenantId, Revision = item.Revision, Decision = "Подтверждено" });
                if (item.OwnerConfirmed && !item.Decisions.Any(x => x.UserId == item.OwnerId && x.Revision == item.Revision))
                    item.Decisions.Add(new PartyDecision { UserId = item.OwnerId, Revision = item.Revision, Decision = "Подтверждено" });
            }
            return state;
        }

        private static DateTime LocalTime(DateTime value)
        {
            return value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;
        }

        public void Save(DemoState state)
        {
            ExecutionTrace.Add("JsonStateStore");
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, json.Serialize(state), Encoding.UTF8);
            if (File.Exists(path))
                File.Replace(temporary, path, null);
            else
                File.Move(temporary, path);
        }
    }

    public interface IDocumentAdapter
    {
        Documentation Create(string kind, Housing property, int tenantId);
    }

    public interface IContractAdapter
    {
        Documentation CreateDraft(Documentation application, int agentId, decimal rate);
        void Open(Documentation contract);
        void Confirm(Documentation contract, User actor);
        void Decline(Documentation contract, User actor);
        void Revise(Documentation contract, decimal rent, decimal rate);
        void Cancel(Documentation contract);
        void FinalizeContract(Documentation contract);
        void Terminate(Documentation contract);
    }

    // Учебный заменитель внешнего сервиса. Договорный документооборот не требует сети.
    public sealed class DocumentAdapterDemo : IDocumentAdapter
    {
        private readonly DealStorage deals;
        public DocumentAdapterDemo(DealStorage deals) { this.deals = deals; }

        public Documentation Create(string kind, Housing property, int tenantId)
        {
            ExecutionTrace.Add("DocumentAdapterDemo");
            Documentation item = new Documentation {
                Id = deals.NextId(), Kind = kind, Status = "Подана",
                PropertyId = property.Id, OwnerId = property.OwnerId, TenantId = tenantId
            };
            return item;
        }
    }

    public sealed class ContractAdapterDemo : IContractAdapter
    {
        private readonly IDocumentAdapter documents;
        private readonly DealStorage deals;
        public ContractAdapterDemo(IDocumentAdapter documents, DealStorage deals) { this.documents = documents; this.deals = deals; }

        public Documentation CreateDraft(Documentation application, int agentId, decimal rate)
        {
            ExecutionTrace.Add("ContractAdapterDemo");
            Documentation existing = deals.All().FirstOrDefault(x =>
                x.Kind == "Договор" && x.ParentId == application.Id && x.Status != "Аннулирован");
            if (existing != null)
            {
                if (existing.AgentId != agentId)
                    throw new InvalidOperationException("Эту заявку оформляет другой агент.");
                return existing;
            }
            Housing reference = new Housing { Id = application.PropertyId, OwnerId = application.OwnerId };
            Documentation item = documents.Create("Договор", reference, application.TenantId);
            item.ParentId = application.Id;
            item.AgentId = agentId;
            item.MonthlyRent = application.MonthlyRent;
            item.StartDate = application.StartDate;
            item.EndDate = application.EndDate;
            item.CommissionRate = rate;
            item.CommissionAmount = decimal.Round(item.MonthlyRent * rate / 100m, 2, MidpointRounding.AwayFromZero);
            item.Revision = 1;
            item.Status = "Черновик";
            return item;
        }

        private static void RequireProject(Documentation item)
        {
            if (item.Status != "Черновик" && item.Status != "На подтверждении" && item.Status != "Отказ стороны")
                throw new InvalidOperationException("Операция доступна только для проекта.");
        }

        public void Open(Documentation contract)
        {
            ExecutionTrace.Add("ContractAdapterDemo");
            if (contract.Status != "Черновик") throw new InvalidOperationException("Нужен черновик.");
            contract.Status = "На подтверждении";
        }

        private static void Record(Documentation contract, User actor, string decision)
        {
            if (contract.Status != "На подтверждении")
                throw new InvalidOperationException("Договор не ожидает решения.");
            if (actor.Id != contract.TenantId && actor.Id != contract.OwnerId)
                throw new InvalidOperationException("Вы не сторона этого договора.");
            ExecutionTrace.Add("Documentation");
            ExecutionTrace.Add("PartyDecision");
            PartyDecision last = contract.Decisions.LastOrDefault(x => x.UserId == actor.Id && x.Revision == contract.Revision);
            if (last != null && last.Decision == decision) return;
            contract.Decisions.Add(new PartyDecision {
                UserId = actor.Id, Revision = contract.Revision,
                Decision = decision, DecidedAtUtc = DateTime.UtcNow
            });
            if (actor.Id == contract.TenantId) contract.TenantConfirmed = decision == "Подтверждено";
            else contract.OwnerConfirmed = decision == "Подтверждено";
            if (decision == "Отказ") contract.Status = "Отказ стороны";
        }

        public void Confirm(Documentation contract, User actor)
        {
            ExecutionTrace.Add("ContractAdapterDemo");
            Record(contract, actor, "Подтверждено");
        }

        public void Decline(Documentation contract, User actor)
        {
            ExecutionTrace.Add("ContractAdapterDemo");
            Record(contract, actor, "Отказ");
        }

        public void Revise(Documentation contract, decimal rent, decimal rate)
        {
            ExecutionTrace.Add("ContractAdapterDemo");
            RequireProject(contract);
            if (rent <= 0 || rate < 0 || rate > 100) throw new InvalidOperationException("Проверьте плату и ставку 0–100.");
            contract.MonthlyRent = rent;
            contract.CommissionRate = rate;
            contract.CommissionAmount = decimal.Round(rent * rate / 100m, 2, MidpointRounding.AwayFromZero);
            contract.Revision++;
            contract.TenantConfirmed = false;
            contract.OwnerConfirmed = false;
            contract.Status = "Черновик";
        }

        public void Cancel(Documentation contract)
        {
            ExecutionTrace.Add("ContractAdapterDemo");
            RequireProject(contract);
            contract.Status = "Аннулирован";
        }

        public void FinalizeContract(Documentation contract)
        {
            ExecutionTrace.Add("ContractAdapterDemo");
            if (contract.Status != "На подтверждении" || !contract.TenantConfirmed || !contract.OwnerConfirmed)
                throw new InvalidOperationException("Нужны подтверждения обеих сторон текущей редакции.");
            contract.Status = "Действует";
        }

        public void Terminate(Documentation contract)
        {
            ExecutionTrace.Add("ContractAdapterDemo");
            if (contract.Status != "Действует")
                throw new InvalidOperationException("Договор не является действующим.");
            contract.Status = "Расторгнут";
        }
    }

    public static class ExecutionTrace
    {
        [ThreadStatic]
        private static List<string> entries;

        public static List<string> Begin()
        {
            entries = new List<string>();
            return entries;
        }

        public static void Add(string name)
        {
            if (entries == null) entries = new List<string>();
            if (!entries.Contains(name)) entries.Add(name);
        }
    }

    public sealed class JilliBilli
    {
        private readonly JsonStateStore store;
        private DemoState state;
        private HousingStorage housing;
        private DealStorage deals;
        private IDocumentAdapter documents;
        private IContractAdapter contracts;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private static readonly object sync = new object();
        public static readonly User[] Users = {
            new User { Id = 1, Name = "Агент Анна", Role = Role.Agent },
            new User { Id = 2, Name = "Владелец Олег", Role = Role.Owner },
            new User { Id = 3, Name = "Арендатор Ирина", Role = Role.Tenant },
            new User { Id = 4, Name = "Агент Борис", Role = Role.Agent },
            new User { Id = 5, Name = "Арендатор Павел", Role = Role.Tenant },
            new User { Id = 6, Name = "Владелец Мария", Role = Role.Owner }
        };

        public JilliBilli(string path) { store = new JsonStateStore(path); Reload(); }
        private void Reload()
        {
            state = store.Load();
            housing = new HousingStorage(state.Housing);
            deals = new DealStorage(state.ExternalDocuments);
            documents = new DocumentAdapterDemo(deals);
            contracts = new ContractAdapterDemo(documents, deals);
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }

        private Documentation Document(string id, string kind)
        {
            Documentation item = deals.Get(id);
            Require(item.Kind == kind, "Неверный вид документа.");
            return item;
        }

        private static void LeadingAgent(User actor, Documentation item)
        {
            Require(actor.Role == Role.Agent && actor.Id == item.AgentId, "Действие доступно ведущему агенту.");
        }

        private void ApplyDue()
        {
            foreach (Documentation request in deals.All().Where(x =>
                x.Kind == "Расторжение" && x.Status == "Одобрена" && x.EffectiveDate.Date <= DateTime.Today).ToList())
            {
                Documentation contract = Document(request.ParentId, "Договор");
                Housing property = housing.Get(contract.PropertyId);
                Require(property.ActiveContractId == contract.Id, "Нарушена связь договора и жилья.");
                contracts.Terminate(contract);
                property.Release(contract.Id);
                request.Status = "Исполнена";
            }
        }

        // args задаются консолью, а все проверки и действия проходят через эту точку входа.
        public string Execute(int userId, string action, params string[] args)
        {
            lock (sync)
            {
                List<string> trace = ExecutionTrace.Begin();
                ExecutionTrace.Add("JilliBilli");
                try
                {
                    Reload();
                    User actor = Users.FirstOrDefault(x => x.Id == userId);
                    Require(actor != null, "Пользователь не найден.");
                    ExecutionTrace.Add("User");
                    ApplyDue();
                    store.Save(state);
                    ValidateArguments(action, args);
                    object result = Dispatch(actor, action, args);
                    Documentation changed = result as Documentation;
                    if (changed != null) deals.Save(changed);
                    store.Save(state);
                    ExecutionTrace.Add("Response");
                    return json.Serialize(new Response {
                        Success = true, Message = "Готово", Data = result, Classes = trace.Distinct().ToArray()
                    });
                }
                catch (Exception error)
                {
                    if (!(error is InvalidOperationException || error is FormatException ||
                          error is OverflowException || error is ArgumentException))
                        throw;
                    Reload();
                    ExecutionTrace.Add("Response");
                    return json.Serialize(new Response {
                        Success = false, Message = error.Message, Data = null,
                        Classes = trace.Distinct().ToArray()
                    });
                }
            }
        }

        private static readonly Dictionary<string, int> ArgumentCounts = new Dictionary<string, int> {
            { "getApplication", 1 }, { "catalog", 0 }, { "properties", 0 },
            { "offer", 5 }, { "publish", 1 }, { "return", 2 }, { "documents", 0 },
            { "apply", 3 }, { "view", 2 }, { "review", 2 }, { "draft", 1 },
            { "termination", 3 }, { "resolve", 2 }, { "confirm", 1 },
            { "decline", 1 }, { "open", 1 }, { "cancel", 1 }, { "revise", 3 },
            { "finalize", 1 }
        };

        private static void ValidateArguments(string action, string[] args)
        {
            int minimum;
            Require(action != null && ArgumentCounts.TryGetValue(action, out minimum),
                "Неизвестная команда.");
            minimum = ArgumentCounts[action];
            Require(args != null && args.Length >= minimum, "Недостаточно параметров команды.");
        }

        private object Dispatch(User actor, string action, string[] a)
        {


            if (action == "getApplication")
            {
                Documentation app = Document(a[0], "Заявка");
                Require(actor.Role == Role.Agent || actor.Id == app.TenantId || actor.Id == app.OwnerId,
                    "Нет доступа к этой заявке.");
                return app;
            }
            if (action == "catalog")
            {
                decimal max = a.Length > 0 && a[0] != "" ? decimal.Parse(a[0]) : decimal.MaxValue;
                Require(max > 0, "Цена должна быть положительной.");
                return housing.Items.Where(x => x.Status == HousingStatus.Available && x.MonthlyPrice <= max)
                    .Select(x => new { x.Id, x.Address, x.Rooms, x.MonthlyPrice, Status = "Доступен" }).ToArray();
            }
            if (action == "properties")
                return housing.Items.Where(x => actor.Role == Role.Agent || x.OwnerId == actor.Id)
                    .Select(x => new { x.Id, x.Address, x.OwnerId, x.MonthlyPrice, Status = StatusName(x.Status), x.ActiveContractId, x.ReviewComment }).ToArray();
            if (action == "offer")
            {
                Require(actor.Role == Role.Owner, "Размещает жильё владелец.");
                int rooms = int.Parse(a[1]);
                decimal price = decimal.Parse(a[2]);
                Require(!string.IsNullOrWhiteSpace(a[0]) && rooms > 0 && price > 0, "Проверьте адрес, комнаты и цену.");
                Require(!string.IsNullOrWhiteSpace(a[3]) && !string.IsNullOrWhiteSpace(a[4]), "Нужны названия фото и документа.");
                Require(!housing.Items.Any(x => string.Equals(x.Address, a[0], StringComparison.OrdinalIgnoreCase)
                    && x.Status != HousingStatus.Withdrawn), "Объект с таким адресом уже есть.");
                
                return housing.Add(actor.Id, a[0], rooms, price, a[3], a[4]);
            }
            if (action == "publish" || action == "return")
            {
                Require(actor.Role == Role.Agent, "Проверку выполняет агент.");
                Housing property = housing.Get(int.Parse(a[0]));
                Require(property.Status == HousingStatus.Review, "Объект не на проверке.");
                if (action == "publish") property.Publish();
                else { Require(!string.IsNullOrWhiteSpace(a[1]), "Укажите причину."); property.ReviewComment = a[1]; }
                return action == "publish" ? "Объект доступен в каталоге." : "Объект остаётся на проверке. Причина: " + a[1];
            }

            if (action == "documents")
                return deals.All().Where(x => (actor.Role == Role.Agent || x.TenantId == actor.Id || x.OwnerId == actor.Id)
                    && (a.Length == 0 || a.Contains(x.Kind))).ToArray();
            if (action == "apply" || action == "view")
            {
                Require(actor.Role == Role.Tenant, "Действие доступно арендатору.");
                Housing property = housing.Get(int.Parse(a[0]));
                Require(property.Status == HousingStatus.Available, "Жильё недоступно.");
                if (action == "view")
                {
                    DateTime slot = DateTime.Parse(a[1]);
                    Require(slot > DateTime.Now, "Выберите будущее время.");
                    Require(!deals.All().Any(x => x.Kind == "Просмотр" && x.PropertyId == property.Id && x.Slot == slot),
                        "Слот уже занят.");
                    Documentation viewing = documents.Create("Просмотр", property, actor.Id);
                    viewing.Slot = slot; viewing.Status = "Запланирован";
                    return viewing;
                }
                Require(!deals.All().Any(x => x.Kind == "Заявка" && x.PropertyId == property.Id && x.TenantId == actor.Id &&
                    (x.Status == "Подана" || x.Status == "Одобрена")), "У вас уже есть активная заявка.");
                DateTime start = DateTime.Parse(a[1]).Date, end = DateTime.Parse(a[2]).Date;
                Require(start >= DateTime.Today && end > start, "Проверьте срок аренды.");
                Documentation application = documents.Create("Заявка", property, actor.Id);
                application.StartDate = start; application.EndDate = end; application.MonthlyRent = property.MonthlyPrice;
                return application;
            }
            if (action == "review")
            {
                Documentation application = Document(a[0], "Заявка");
                Require(actor.Role == Role.Owner && application.OwnerId == actor.Id, "Это заявка другому владельцу.");
                Require(application.Status == "Подана", "Заявка уже рассмотрена.");
                Require(housing.Get(application.PropertyId).Status == HousingStatus.Available, "Объект уже недоступен.");
                Require(a[1] == "1" || a[1] == "2", "Выберите 1 или 2.");
                application.Status = a[1] == "1" ? "Одобрена" : "Отклонена";
                return application;
            }

            if (action == "draft")
            {
                Require(actor.Role == Role.Agent, "Оформляет договор агент.");
                Documentation application = Document(a[0], "Заявка");
                Require(application.Status == "Одобрена", "Нужна одобренная заявка.");
                Require(housing.Get(application.PropertyId).Status == HousingStatus.Available, "Объект недоступен.");
                return contracts.CreateDraft(application, actor.Id, 15m);
            }
            if (action == "termination")
            {
                Documentation contract = Document(a[0], "Договор");
                Require(actor.Id == contract.TenantId || actor.Id == contract.OwnerId, "Запрос подаёт сторона договора.");
                Require(contract.Status == "Действует", "Нужен действующий договор.");
                Require(!deals.All().Any(x => x.Kind == "Расторжение" && x.ParentId == contract.Id &&
                    (x.Status == "Подана" || x.Status == "Одобрена")), "Уже есть запрос на расторжение.");
                DateTime date = DateTime.Parse(a[1]).Date;
                Require(date >= DateTime.Today && !string.IsNullOrWhiteSpace(a[2]), "Укажите дату и причину.");
                Documentation request = documents.Create("Расторжение", housing.Get(contract.PropertyId), contract.TenantId);
                request.ParentId = contract.Id; request.EffectiveDate = date; request.Reason = a[2];
                return request;
            }
            if (action == "resolve")
            {
                Require(actor.Role == Role.Agent, "Решение принимает агент.");
                Documentation request = Document(a[0], "Расторжение");
                Require(request.Status == "Подана", "Запрос уже рассмотрен.");
                Require(a[1] == "1" || a[1] == "2", "Выберите 1 или 2.");
                request.Status = a[1] == "1" ? "Одобрена" : "Отклонена";
                ApplyDue();
                return request;
            }
            Documentation c = Document(a[0], "Договор");
            if (action == "confirm") { contracts.Confirm(c, actor); return c; }
            if (action == "decline") { contracts.Decline(c, actor); return c; }
            LeadingAgent(actor, c);
            if (action == "open") { contracts.Open(c); return c; }
            if (action == "cancel") { contracts.Cancel(c); return c; }
            if (action == "revise")
            {
                contracts.Revise(c, decimal.Parse(a[1]), decimal.Parse(a[2]));
                return c;
            }
            if (action == "finalize")
            {
                Documentation app = Document(c.ParentId, "Заявка");
                Require(app.Status == "Одобрена", "Заявка уже недоступна.");
                Housing property = housing.Get(c.PropertyId);
                Require(property.Status == HousingStatus.Available, "Жильё уже сдано.");
                contracts.FinalizeContract(c);
                property.Rent(c.Id);
                app.Status = "Оформлена";
                return c;
            }
            throw new InvalidOperationException("Неизвестная команда.");
        }

        private static string StatusName(HousingStatus value)
        {
            switch (value) {
                case HousingStatus.Review: return "На проверке";
                case HousingStatus.Available: return "Доступен";
                case HousingStatus.Rented: return "Сдан";
                default: return "Снят";
            }
        }
    }
}
