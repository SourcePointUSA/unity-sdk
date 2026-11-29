using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using ConsentManagementProvider;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class AndroidConsentJsonCompatibilityTests
{
    private const string GdprPayload = "{\"gdpr\":{\"apply\":false,\"grants\":{},\"consentStatus\":{";
    private static readonly Assembly RuntimeAssembly = typeof(CMP).Assembly;
    private static readonly Type ProxyType = RuntimeAssembly.GetType("ConsentManagementProvider.Android.SpClientProxy");
    private static readonly FieldInfo DispatchQueue = RuntimeAssembly
        .GetType("ConsentManagementProvider.Observer.BroadcastEventDispatcher").GetField("actions");
    private static readonly FieldInfo CmpInstance = typeof(CMP)
        .GetField("instance", BindingFlags.NonPublic | BindingFlags.Static);

    private object previousCmp;
    private object previousQueue;
    private ConcurrentQueue<Action> actions;
    private GameObject receiverObject;
    private CallbackReceiver receiver;
    private object proxy;

    [SetUp]
    public void SetUp()
    {
        previousCmp = CmpInstance.GetValue(null);
        previousQueue = DispatchQueue.GetValue(null);
        var cmp = new CMP();
        typeof(CMP).GetProperty(nameof(CMP.UseGDPR)).SetValue(cmp, true);
        CmpInstance.SetValue(null, cmp);
        actions = new ConcurrentQueue<Action>();
        DispatchQueue.SetValue(null, actions);
        proxy = FormatterServices.GetUninitializedObject(ProxyType);
        receiverObject = new GameObject("Consent callback receiver");
        receiver = receiverObject.AddComponent<CallbackReceiver>();
        ConsentMessenger.AddListener<IOnConsentReady>(receiverObject);
        ConsentMessenger.AddListener<IOnConsentSpFinished>(receiverObject);
        ConsentMessenger.AddListener<IOnConsentUIReady>(receiverObject);
        ConsentMessenger.AddListener<IOnConsentError>(receiverObject);
    }

    [TearDown]
    public void TearDown()
    {
        ConsentMessenger.RemoveListener<IOnConsentReady>(receiverObject);
        ConsentMessenger.RemoveListener<IOnConsentSpFinished>(receiverObject);
        ConsentMessenger.RemoveListener<IOnConsentUIReady>(receiverObject);
        ConsentMessenger.RemoveListener<IOnConsentError>(receiverObject);
        UnityEngine.Object.DestroyImmediate(receiverObject);
        DispatchQueue.SetValue(null, previousQueue);
        CmpInstance.SetValue(null, previousCmp);
    }

    [TestCase("\"hasConsentData\":null", false)]
    [TestCase("", false)]
    [TestCase("\"hasConsentData\":true", true)]
    [TestCase("\"hasConsentData\":false", false)]
    public void GdprNoMessagePayloadDeliversConsentAndCompletion(string consentStatus, bool expected)
    {
        string payload = GdprPayload + consentStatus + "}}}";

        InvokeCallback("onConsentReady", payload);
        InvokeCallback("onSpFinished", payload);
        DispatchCallbacks();

        Assert.That(receiver.Callbacks, Is.EqualTo(new[] { "onConsentReady", "onSpFinished" }));
        bool hasConsentData = receiver.Consents.gdpr.consents.consentStatus.hasConsentData;
        Assert.That(hasConsentData, Is.EqualTo(expected));
    }

    [TestCase("onConsentReady")]
    [TestCase("onSpFinished")]
    public void MalformedConsentCallbackReportsWrapperCodeAndInnerException(string callback)
    {
        const string payload = GdprPayload + "\"hasConsentData\":{}}}}";
        LogAssert.Expect(LogType.Error, new Regex(@"gdpr\.consentStatus\.hasConsentData"));
        LogAssert.Expect(LogType.Error, "Error message: Error deserializing JSON.");
        LogAssert.Expect(LogType.Error, new Regex("^Stack Trace:"));

        InvokeCallback(callback, payload);
        DispatchCallbacks();

        Assert.That(receiver.Callbacks, Is.EqualTo(new[] { "onError" }));
        Assert.That(receiver.Error.Data["spCode"], Is.EqualTo("unity_android_callback_deserialization_failed"));
        Assert.That(receiver.Error.Data["callback"], Is.EqualTo(callback));
        Assert.That(receiver.Error.InnerException, Is.InstanceOf<JsonException>());
        Assert.That(receiver.Error.InnerException.Message, Does.Contain("gdpr.consentStatus.hasConsentData"));
    }

    [Test]
    public void CcpaConsentNormalizesMissingRejectedArrays()
    {
        var consent = new CcpaConsent("ccpa-id", null, "usp", (string[])null, (string[])null, null, true, null, null, null, null);
        Assert.That(consent.rejectedCategories, Is.Empty);
        Assert.That(consent.rejectedVendors, Is.Empty);
    }

    [Test]
    public void BaseGdprUnwrapperPreservesAcceptedCategories()
    {
        var assembly = typeof(CcpaConsent).Assembly;
        var wrapperType = assembly.GetType("ConsentManagementProvider.Json.SpGdprConsentWrapperAndroid");
        var helperType = assembly.GetType("ConsentManagementProvider.Json.JsonUnwrapperHelper");
        Assert.That(wrapperType, Is.Not.Null);
        Assert.That(helperType, Is.Not.Null);
        var wrapper = Activator.CreateInstance(wrapperType);
        wrapperType.GetField("acceptedCategories").SetValue(wrapper, new List<string> { "category-a" });
        var unwrapMethod = helperType.GetMethod("UnwrapBaseSpGdprConsent", BindingFlags.NonPublic | BindingFlags.Static);
        var consent = (GdprConsent)unwrapMethod.MakeGenericMethod(wrapperType).Invoke(null, new[] { wrapper });
        Assert.That(consent.acceptedCategories, Is.EqualTo(new[] { "category-a" }));
    }

    [Test]
    public void CcpaWrapperRetainsNullableSignedLspa()
    {
        var wrapperType = typeof(CcpaConsent).Assembly.GetType("ConsentManagementProvider.Json.CcpaConsentWrapper");
        var signedLspa = wrapperType.GetField("signedLspa");
        Assert.That(signedLspa.FieldType, Is.EqualTo(typeof(bool?)));
    }

    private void InvokeCallback(string callback, string payload)
    {
        ProxyType.GetMethod(callback, BindingFlags.NonPublic | BindingFlags.Instance,
            null, new[] { typeof(string) }, null).Invoke(proxy, new object[] { payload });
    }

    private void DispatchCallbacks()
    {
        while (actions.TryDequeue(out Action action))
            action();
    }

    public sealed class CallbackReceiver : MonoBehaviour, IOnConsentReady, IOnConsentSpFinished,
        IOnConsentUIReady, IOnConsentError
    {
        public readonly List<string> Callbacks = new List<string>();
        public SpConsents Consents { get; private set; }
        public Exception Error { get; private set; }

        public void OnConsentReady(SpConsents consents)
        {
            Consents = consents;
            Callbacks.Add("onConsentReady");
        }

        public void OnConsentSpFinished() => Callbacks.Add("onSpFinished");

        public void OnConsentUIReady() => Callbacks.Add("onUIReady");

        public void OnConsentError(Exception exception)
        {
            Error = exception;
            Callbacks.Add("onError");
        }
    }
}
