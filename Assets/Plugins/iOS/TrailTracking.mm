#import <AppTrackingTransparency/AppTrackingTransparency.h>
#import <UIKit/UIKit.h>

extern "C" void OrbitHuntLightImpact()
{
    dispatch_async(dispatch_get_main_queue(), ^{
        UIImpactFeedbackGenerator *impact =
            [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleLight];
        if (@available(iOS 13.0, *))
            [impact impactOccurredWithIntensity:0.5];
        else
            [impact impactOccurred];
    });
}

extern "C" int TrailTrackingCheckAuthorization()
{
    // Unity polls from the main thread. Native callbacks also update state there.
    static bool requested = false;
    static bool pending = false;
    if (pending) return 0;
    if (requested || ATTrackingManager.trackingAuthorizationStatus != ATTrackingManagerAuthorizationStatusNotDetermined)
        return 1;
    if (UIApplication.sharedApplication.applicationState != UIApplicationStateActive)
        return 0;

    requested = true;
    pending = true;
    [ATTrackingManager requestTrackingAuthorizationWithCompletionHandler:^(ATTrackingManagerAuthorizationStatus status) {
        dispatch_async(dispatch_get_main_queue(), ^{
            pending = false;
        });
    }];
    return 0;
}
