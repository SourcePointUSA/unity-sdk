using System;
using ConsentManagementProvider.Json;
using ConsentManagementProvider.EventHandlerInterface;
using ConsentManagementProvider.Observer;
using Newtonsoft.Json;
using UnityEngine;

namespace ConsentManagementProvider.Android
{
    internal class SpClientProxy : AndroidJavaProxy
    {
        static readonly string NativeJavaInterfaceName = "com.sourcepoint.cmplibrary.UnitySpClient";
        static readonly string SpConsentsJsonBridgeName = "com.sourcepoint.unity.SpConsentsJsonBridge";
        private const string CallbackDeserializationErrorCode = "unity_android_callback_deserialization_failed";
        internal SpConsents _spConsents = null;
        private Func<AndroidJavaObject, string> spConsentsJsonConverter = ConvertSpConsentsToJson;
        
        public SpClientProxy() : base(new AndroidJavaClass(NativeJavaInterfaceName)) { }

        /**
         * It is invoked when the WebView has been already loaded with all the consent Info
         */
        void onUIReady(AndroidJavaObject view)
        {
            CmpDebugUtil.Log("I've reached the C# onUIReady");
            ConsentWrapperAndroid.consentLib.Call("showView", view);
            CmpDebugUtil.Log("C# : View showing passed to Android's consent lib");
            ConsentMessenger.Broadcast<IOnConsentUIReady>();
        }

        /**
         * It is invoked when the interaction with WebView is done, consent sent and we are ready to close the WebView
         */
        void onUIFinished(AndroidJavaObject view)
        {
            CmpDebugUtil.Log("I've reached the C# onUIFinished");
            ConsentWrapperAndroid.consentLib.Call("removeView", view);
            CmpDebugUtil.Log("C# : View removal passed to Android's consent lib");
            ConsentMessenger.Broadcast<IOnConsentUIFinished>();
        }

        AndroidJavaObject onAction(AndroidJavaObject view, AndroidJavaObject actionType)
        {
            CmpDebugUtil.Log("I've reached the C# onAction!");
            
            CmpDebugUtil.Log("Trying to unwrap ActionType... ");
            AndroidJavaObject wrapper = actionType.Call<AndroidJavaObject>("getActionType");
            CONSENT_ACTION_TYPE unwrappedType = (CONSENT_ACTION_TYPE)wrapper.Call<int>("getCode");
            CmpDebugUtil.Log("Unwrapped ActionType is: " + unwrappedType);

            string customActionId = actionType.Call<string>("getCustomActionId");
            CmpDebugUtil.Log("Unwrapped CustomActionId is: " + customActionId);

            SpAction spAction = new SpAction(unwrappedType, customActionId);

            CmpDebugUtil.Log("Trying to put \"pb_key\", \"pb_value\" in pubData");
            AndroidJavaObject pubData = actionType.Call<AndroidJavaObject>("getPubData");
            pubData.Call<AndroidJavaObject>("put", "pb_key", "pb_value");
            CmpDebugUtil.Log("PUT IS SUCCESSFUL");

            ConsentMessenger.Broadcast<IOnConsentAction>(spAction);
            CmpDebugUtil.Log("Now I'll return actionType back to Java...");
            return actionType;
        }

        void onConsentReady(string spConsents) 
        {
            CmpDebugUtil.Log("I've reached the C# onConsentReady with json string: " + spConsents);

            DispatchConsent<IOnConsentReady>(spConsents, nameof(onConsentReady));
        }
        
        /**
         * It is invoked when the interaction with native WebView is done, consent sent, JSON received and CMP is ready to close the WebView
         */
        void onSpFinished(string spConsents)
        {
            CmpDebugUtil.ForceEnableNextCmpLog();
            CmpDebugUtil.LogWarning($"I've reached the C# onSpFinished with JSON spConsents={spConsents}");
            Console.WriteLine($"spConsents= `{spConsents}");

            DispatchConsent<IOnConsentSpFinished>(spConsents, nameof(onSpFinished));
        }

        private void DispatchConsent<T>(string json, string callback) where T : IConsentEventHandler
        {
            BroadcastEventDispatcher.Execute(() =>
            {
                try
                {
                    SpConsents consents = JsonUnwrapperAndroid.UnwrapSpConsents(json);
                    _spConsents = consents;
                    ConsentMessenger.Broadcast<T>(consents);
                }
                catch (JsonException exception)
                {
                    exception.Data["spCode"] = CallbackDeserializationErrorCode;
                    exception.Data["callback"] = callback;
                    ConsentMessenger.Broadcast<IOnConsentError>(exception);
                }
                catch (Exception e)
                {
                    ConsentMessenger.Broadcast<IOnConsentError>(e);
                }
            });
        }

        void onError(AndroidJavaObject rawThrowableObject)
        {
            CmpDebugUtil.ForceEnableNextCmpLog();
            CmpDebugUtil.LogError("I've reached the C# onError : " + rawThrowableObject.ToString());
            Exception exception = CmpJavaToUnityUtils.ConvertThrowableToError(rawThrowableObject);
            CmpDebugUtil.ForceEnableNextCmpLog();
            CmpDebugUtil.LogError("Exception converted successfully : " + exception.ToString());
            ConsentMessenger.Broadcast<IOnConsentError>(exception);
        }

        #region Not implemented or implemented partially
        void onConsentReady(AndroidJavaObject spConsents)
        {
            onConsentReady(spConsentsJsonConverter(spConsents));
        }

        void onSpFinished(AndroidJavaObject spConsents)
        {
            onSpFinished(spConsentsJsonConverter(spConsents));
        }

        private static string ConvertSpConsentsToJson(AndroidJavaObject spConsents)
        {
            using (AndroidJavaClass jsonBridge = new AndroidJavaClass(SpConsentsJsonBridgeName))
            {
                return jsonBridge.CallStatic<string>("toJson", spConsents);
            }
        }

        /**
         * It is invoked when the message is available to the client App
         */
        void onMessageReady(AndroidJavaObject spMessage)//(message: SPMessage)
        {
            //TO-DO
            CmpDebugUtil.Log("I've reached the C# onMessageReady");
            //ConsentMessenger.Broadcast<IOnConsentMessageReady>(unwrappedspMessage);
        }
        #endregion
    }
}
