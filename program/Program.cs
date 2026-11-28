using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace JilliBilliApp
{
    internal static class Program
    {
        private static string Ask(string text)
        {
            Console.Write(text + ": ");
            string value = Console.ReadLine();
            if (value == null) throw new EndOfStreamException();
            return value.Trim();
        }

        private static void Show(string response)
        {
            Response item = new JavaScriptSerializer().Deserialize<Response>(response);
            Console.WriteLine();
            Console.WriteLine(item.Success ? item.Message : "Ошибка: " + item.Message);
            if (item.Success)
            {
                System.Collections.ICollection list = item.Data as System.Collections.ICollection;
                if (list != null && list.Count == 0)
                    Console.WriteLine("Ничего не найдено.");
            }
            Console.WriteLine("Ответ JilliBilli (JSON):");
            Console.WriteLine(FormatJson(response));
            Console.WriteLine("Задействованные классы: " + string.Join(" → ", item.Classes));
            Console.WriteLine();
        }


        private static string FormatJson(string json)
        {
            StringBuilder result = new StringBuilder();
            int depth = 0;
            bool inString = false;
            bool escaped = false;
            foreach (char character in json)
            {
                if (inString)
                {
                    result.Append(character);
                    if (escaped) escaped = false;
                    else if (character == '\\') escaped = true;
                    else if (character == '"') inString = false;
                    continue;
                }
                switch (character)
                {
                    case '"':
                        inString = true;
                        result.Append(character);
                        break;
                    case '{':
                    case '[':
                        result.Append(character);
                        depth++;
                        result.AppendLine().Append(' ', depth * 2);
                        break;
                    case '}':
                    case ']':
                        depth--;
                        result.AppendLine().Append(' ', depth * 2).Append(character);
                        break;
                    case ',':
                        result.Append(character).AppendLine().Append(' ', depth * 2);
                        break;
                    case ':':
                        result.Append(": ");
                        break;
                    default:
                        if (!char.IsWhiteSpace(character)) result.Append(character);
                        break;
                }
            }
            return result.ToString();
        }


        private sealed class MenuItem
        {
            public string Title;
            public Action Run;
            public MenuItem(string title, Action run) { Title = title; Run = run; }
        }

        private static void Choose(string title, params MenuItem[] items)
        {
            while (true)
            {
                Console.WriteLine("\n" + title);
                for (int i = 0; i < items.Length; i++)
                    Console.WriteLine((i + 1) + " — " + items[i].Title);
                Console.WriteLine("0 — Назад");
                string answer = Ask("Выбор");
                if (answer == "0") return;
                int number;
                if (!int.TryParse(answer, out number) || number < 1 || number > items.Length)
                {
                    Console.WriteLine("Выберите номер из списка.");
                    continue;
                }
                items[number - 1].Run();
            }
        }

        private static void Menu(JilliBilli system, User user)
        {
            Action<string, string[]> send = (action, values) => Show(system.Execute(user.Id, action, values));
            Action documents = () => send("documents", new[] { "Заявка", "Просмотр" });
            Action offer = () => send("offer", new[] { Ask("Адрес"), Ask("Комнат"),
                Ask("Плата в месяц, руб."), Ask("Название файла фотографии"), Ask("Название файла документа") });
            Action search = () => {
                string response = system.Execute(user.Id, "catalog", Ask("Максимальная цена, Enter — любая"));
                Show(response);
                Response result = new JavaScriptSerializer().Deserialize<Response>(response);
                System.Collections.ICollection found = result.Data as System.Collections.ICollection;
                if (!result.Success || found == null || found.Count == 0) return;
                Choose("Действия с выбранным жильём",
                    new MenuItem("Подать заявку на аренду", () => send("apply",
                        new[] { Ask("ID жилья"), Ask("Начало ГГГГ-ММ-ДД"), Ask("Окончание ГГГГ-ММ-ДД") })),
                    new MenuItem("Записаться на просмотр (по желанию)", () => send("view",
                        new[] { Ask("ID жилья"), Ask("Время ГГГГ-ММ-ДД ЧЧ:ММ") })));
            };
            Action partyContracts = () => {
                send("documents", new[] { "Договор", "Расторжение" });
                Choose("Моя аренда",
                    new MenuItem("Подтвердить условия договора", () => send("confirm", new[] { Ask("ID договора") })),
                    new MenuItem("Отклонить условия договора", () => send("decline", new[] { Ask("ID договора") })),
                    new MenuItem("Запросить расторжение", () => send("termination",
                        new[] { Ask("ID договора"), Ask("Дата ГГГГ-ММ-ДД"), Ask("Причина") })));
            };
            Action applications = () => {
                send("documents", new[] { "Заявка" });
                Choose("Входящие заявки",
                    new MenuItem("Принять решение по заявке", () => send("review",
                        new[] { Ask("ID заявки"), Ask("1 — одобрить; 2 — отклонить") })));
            };
            Action inspection = () => {
                send("properties", new string[0]);
                Choose("Проверка жилья",
                    new MenuItem("Опубликовать", () => send("publish", new[] { Ask("ID жилья") })),
                    new MenuItem("Вернуть на доработку", () => send("return", new[] { Ask("ID жилья"), Ask("Причина") })));
            };
            Action agentContracts = () => {
                send("documents", new[] { "Заявка", "Договор" });
                string applicationId = Ask("ID заявки (Enter — только список действий)");
                if (applicationId != "")
                    send("getApplication", new[] { applicationId });
                Choose("Оформление аренды",
                    new MenuItem("Создать проект по одобренной заявке", () => send("draft", new[] { Ask("ID заявки") })),
                    new MenuItem("Работать с проектом договора", () => Choose("Проект договора",
                        new MenuItem("Открыть на подтверждение", () => send("open", new[] { Ask("ID договора") })),
                        new MenuItem("Завершить оформление", () => send("finalize", new[] { Ask("ID договора") })),
                        new MenuItem("Изменить условия", () => send("revise",
                            new[] { Ask("ID договора"), Ask("Новая месячная плата"), Ask("Комиссия, процентов") })),
                        new MenuItem("Аннулировать проект", () => send("cancel", new[] { Ask("ID договора") })))));
            };
            string title = "Пользователь: " + user.Name + ". Для смены пользователя выберите 0.";
            if (user.Role == Role.Tenant)
                Choose(title,
                    new MenuItem("Найти жильё", search),
                    new MenuItem("Мои заявки и просмотры", documents),
                    new MenuItem("Моя аренда", partyContracts));
            else if (user.Role == Role.Owner)
                Choose(title,
                    new MenuItem("Моё жильё", () => {
                        send("properties", new string[0]);
                        Choose("Моё жильё", new MenuItem("Разместить жильё", offer));
                    }),
                    new MenuItem("Входящие заявки", applications),
                    new MenuItem("Моя аренда", partyContracts));
            else
                Choose(title,
                    new MenuItem("Проверить жильё", inspection),
                    new MenuItem("Оформить аренду", agentContracts),
                    new MenuItem("Рассмотреть расторжение", () => {
                        send("documents", new[] { "Расторжение" });
                        Choose("Запросы на расторжение",
                            new MenuItem("Принять решение", () => send("resolve",
                                new[] { Ask("ID запроса"), Ask("1 — одобрить; 2 — отклонить") })));
                    }));
        }

        private static string FindDataDirectory()
        {
            DirectoryInfo directory = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "JilliBilli.csproj")))
                    return directory.FullName;
                directory = directory.Parent;
            }
            return AppDomain.CurrentDomain.BaseDirectory;
        }

        public static int Main(string[] args)
        {
            Console.InputEncoding = Encoding.UTF8;
            Console.OutputEncoding = Encoding.UTF8;
            Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
            string directory = args.Length > 0 ? Path.GetFullPath(args[0]) : FindDataDirectory();
            try
            {
                Directory.CreateDirectory(directory);
                using (FileStream appLock = new FileStream(Path.Combine(directory, "jillibilli.lock"),
                    FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                {
                    JilliBilli system = new JilliBilli(Path.Combine(directory, "data.json"));
                    Console.WriteLine("JilliBilli — учебная консоль. Документооборот выполняют демонстрационные адаптеры.");
                    while (true)
                    {
                        Console.WriteLine("\nВыберите роль: 1 — арендодатель; 2 — арендатор; 3 — агент; 0 — выход");
                        string selected = Ask("Роль");
                        if (selected == "0") return 0;
                        int role;
                        if (!int.TryParse(selected, out role) || role < 1 || role > 3) continue;
                        Role selectedRole = role == 1 ? Role.Owner : role == 2 ? Role.Tenant : Role.Agent;
                        foreach (User user in JilliBilli.Users.Where(x => x.Role == selectedRole))
                            Console.WriteLine(user.Id + " — " + user.Name);
                        int id;
                        if (!int.TryParse(Ask("ID пользователя"), out id)) continue;
                        User current = JilliBilli.Users.FirstOrDefault(x => x.Id == id && x.Role == selectedRole);
                        if (current != null) Menu(system, current);
                        else Console.WriteLine("У выбранной роли нет пользователя с таким ID.");
                    }
                }
            }
            catch (EndOfStreamException) { return 0; }
            catch (Exception error)
            {
                Console.WriteLine("Не удалось продолжить: " + error.Message);
                Console.WriteLine("Проверьте файл data.json и убедитесь, что другая копия программы закрыта.");
                return 1;
            }
        }
    }
}
