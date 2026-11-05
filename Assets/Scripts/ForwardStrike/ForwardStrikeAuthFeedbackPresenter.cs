using UnityEngine;

/// <summary>
/// Controls the five prebuilt authentication feedback panels.
/// Attach this component to the Warning object and bind each child panel in the Inspector.
/// </summary>
public sealed class ForwardStrikeAuthFeedbackPresenter : MonoBehaviour
{
    [Header("注册提示")]
    [SerializeField] private GameObject signUpSucceed;
    [SerializeField] private GameObject signUpFailed;
    [SerializeField] private GameObject setPasswordFailed;

    [Header("登录提示")]
    [SerializeField] private GameObject loginError;
    [SerializeField] private GameObject subscriptionError;

    private void Awake()
    {
        HideAll();
    }

    public void ShowSignUpSucceed()
    {
        ShowOnly(signUpSucceed);
    }

    public void ShowSignUpFailed()
    {
        ShowOnly(signUpFailed);
    }

    public void ShowSetPasswordFailed()
    {
        ShowOnly(setPasswordFailed);
    }

    public void ShowLoginError()
    {
        ShowOnly(loginError);
    }

    public void ShowSubscriptionError()
    {
        ShowOnly(subscriptionError);
    }

    public void HideAll()
    {
        SetActive(signUpSucceed, false);
        SetActive(signUpFailed, false);
        SetActive(setPasswordFailed, false);
        SetActive(loginError, false);
        SetActive(subscriptionError, false);
    }

    private void ShowOnly(GameObject target)
    {
        HideAll();
        SetActive(target, true);
    }

    private static void SetActive(GameObject target, bool active)
    {
        if (target != null) target.SetActive(active);
    }
}
