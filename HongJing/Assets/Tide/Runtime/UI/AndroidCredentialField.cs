#if UNITY_ANDROID && !UNITY_EDITOR
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Tide.Client
{
    // TMP draws the resting value. Only Android's EditText owns an active edit,
    // including IME composition, selection and hardware key events.
    internal sealed class AndroidCredentialField : TMP_InputField
    {
        internal bool Secret;
        AndroidJavaObject session;
        bool fallback;

        public override void OnPointerClick(PointerEventData e)
        {
            if(e.button==PointerEventData.InputButton.Left) Edit();
        }

        public override void OnSubmit(BaseEventData e)
        {
            if(fallback){base.OnSubmit(e);return;}
            Edit();
            e?.Use();
        }

        public override void OnCancel(BaseEventData e)
        {
            if(fallback){base.OnCancel(e);return;}
            Deselect();
            e?.Use();
        }

        internal void Edit()
        {
            if(session!=null||!IsActive()||!IsInteractable()||readOnly)return;
            if(fallback){ActivateInputField();return;}
            try
            {
                using var player=new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var host=player.GetStatic<AndroidJavaObject>("currentActivity");
                session=new AndroidJavaObject("org.tideworks.community.CredentialEdit",
                    host,text,Secret,characterLimit);
            }
            catch(AndroidJavaException){UseUnityKeyboard();}
        }

        void UseUnityKeyboard()
        {
            fallback=true;
            shouldActivateOnSelect=true;
            ActivateInputField();
        }

        protected override void LateUpdate()
        {
            if(session==null){base.LateUpdate();return;}
            int status=session.Call<int>("status");
            if(status==0)return;
            using var finished=session;
            session=null;
            if(status<0){UseUnityKeyboard();return;}
            if(status==2||status==3)
            {
                text=finished.Call<string>("value");
                SendOnEndEdit();
            }
            Deselect();
            if(status==3)SendOnSubmit();
        }

        void Deselect()
        {
            var events=EventSystem.current;
            if(events&&events.currentSelectedGameObject==gameObject)
                events.SetSelectedGameObject(null);
        }

        public override void OnDeselect(BaseEventData e)
        {
            Close();
            base.OnDeselect(e);
        }

        protected override void OnDisable()
        {
            Close();
            base.OnDisable();
        }

        void Close()
        {
            if(session==null)return;
            session.Call("close");
            session.Dispose();
            session=null;
        }
    }
}
#endif
