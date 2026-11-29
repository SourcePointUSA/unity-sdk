using Newtonsoft.Json;

namespace ConsentManagementProvider.Json
{
    internal class ConsentStatusWrapper
    {
#nullable enable
        public bool? rejectedAny;
        public bool? rejectedLI;
        public bool? consentedAll;
        public bool? consentedToAll;
        public bool? consentedToAny;
        public bool? rejectedAll;
        public bool? vendorListAdditions;
        public bool? legalBasisChanges;
        public GranularStatusWrapper? granularStatus;
        public object? rejectedVendors;
        public object? rejectedCategories;
#nullable disable
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public bool hasConsentData;
    }
}
