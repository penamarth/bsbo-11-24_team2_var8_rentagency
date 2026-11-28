using System;
using System.Collections.Generic;

namespace JilliBilliApp
{
    public enum Role { Agent = 1, Owner = 2, Tenant = 3 }
    public enum HousingStatus { Review, Available, Rented, Withdrawn }

    public sealed class User
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public Role Role { get; set; }
    }

    public sealed class Photo
    {
        public Photo() { ExecutionTrace.Add("Photo"); }
        public string FileName { get; set; }
    }

    public sealed class PropertyDocument
    {
        public PropertyDocument() { ExecutionTrace.Add("PropertyDocument"); }
        public string FileName { get; set; }
        public string Kind { get; set; }
    }

    public sealed class Housing
    {
        public int Id { get; set; }
        public int OwnerId { get; set; }
        public string Address { get; set; }
        public int Rooms { get; set; }
        public decimal MonthlyPrice { get; set; }
        public HousingStatus Status { get; set; }
        public string ActiveContractId { get; set; }
        public string ReviewComment { get; set; }
        public List<Photo> Photos { get; set; }
        public List<PropertyDocument> Documents { get; set; }

        public Housing()
        {
            ExecutionTrace.Add("Housing");
            Photos = new List<Photo>();
            Documents = new List<PropertyDocument>();
        }

        public void Publish()
        {
            ExecutionTrace.Add("Housing");
            if (Status != HousingStatus.Review)
                throw new InvalidOperationException("Объект уже прошёл проверку.");
            Status = HousingStatus.Available;
        }

        public void Rent(string contractId)
        {
            ExecutionTrace.Add("Housing");
            if (Status != HousingStatus.Available)
                throw new InvalidOperationException("Жильё уже занято или недоступно.");
            ActiveContractId = contractId;
            Status = HousingStatus.Rented;
        }

        public void Release(string contractId)
        {
            ExecutionTrace.Add("Housing");
            if (ActiveContractId != contractId)
                throw new InvalidOperationException("Жильё закреплено за другим договором.");
            ActiveContractId = null;
            Status = HousingStatus.Available;
        }
    }

    public sealed class PartyDecision
    {
        public int UserId { get; set; }
        public int Revision { get; set; }
        public string Decision { get; set; }
        public DateTime? DecidedAtUtc { get; set; }
    }

    // Универсальная запись внешнего документооборота для учебного адаптера.
    public sealed class Documentation
    {
        public string Id { get; set; }
        public string Kind { get; set; }
        public string Status { get; set; }
        public int PropertyId { get; set; }
        public int TenantId { get; set; }
        public int OwnerId { get; set; }
        public int AgentId { get; set; }
        public string ParentId { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public decimal MonthlyRent { get; set; }
        public decimal CommissionRate { get; set; }
        public decimal CommissionAmount { get; set; }
        public int Revision { get; set; }
        public bool TenantConfirmed { get; set; }
        public bool OwnerConfirmed { get; set; }
        public DateTime Slot { get; set; }
        public string Reason { get; set; }
        public DateTime EffectiveDate { get; set; }
        public List<PartyDecision> Decisions { get; set; }
        public Documentation() { Decisions = new List<PartyDecision>(); }

    }

    public sealed class Response
    {
        public bool Success { get; set; }
        public string Message { get; set; }
        public object Data { get; set; }
        public string[] Classes { get; set; }
    }
}
