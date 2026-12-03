using System;
using System.Threading.Tasks;
using Firebase;
using Firebase.Auth;
using UnityEngine;

public static class FirebaseGoogleSignIn
{
    private static bool _initialized;
    private static Task _initTask;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        _initialized = false;
        _initTask = null;
    }

    public static Task InitializeIfNeeded()
    {
        if (_initialized) return Task.CompletedTask;
        if (_initTask != null && !_initTask.IsFaulted && !_initTask.IsCanceled)
            return _initTask;

        _initTask = InitializeCoreAsync();
        return _initTask;
    }

    private static async Task InitializeCoreAsync()
    {
        var status = await FirebaseApp.CheckAndFixDependenciesAsync();
        if (status != DependencyStatus.Available)
        {
            _initTask = null;
            throw new Exception("Firebase dependencies are not resolved: " + status);
        }

        _initialized = true;
    }

    public static async Task<FirebaseUser> SignInWithIdTokenAsync(string idToken)
    {
        await InitializeIfNeeded();

        var auth = FirebaseAuth.DefaultInstance;
        // Only the ID token is required for Firebase sign-in
        var credential = GoogleAuthProvider.GetCredential(idToken, null);
        var user = await auth.SignInWithCredentialAsync(credential);

        return user;
    }
}