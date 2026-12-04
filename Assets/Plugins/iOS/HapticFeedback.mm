// Rung Taptic cho iOS, gọi từ Haptics.cs. Giá trị style khớp enum HapticType:
// 1 Light, 2 Medium, 3 Heavy, 4 Tick.
#import <UIKit/UIKit.h>

static UIImpactFeedbackGenerator* _light;
static UIImpactFeedbackGenerator* _medium;
static UIImpactFeedbackGenerator* _heavy;
static UISelectionFeedbackGenerator* _selection;

extern "C" void HapticFeedbackPlay(int style)
{
    if (_light == nil)
    {
        _light = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleLight];
        _medium = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleMedium];
        _heavy = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleHeavy];
        _selection = [[UISelectionFeedbackGenerator alloc] init];
    }
    switch (style)
    {
        case 1: [_light impactOccurred]; [_light prepare]; break;
        case 2: [_medium impactOccurred]; [_medium prepare]; break;
        case 3: [_heavy impactOccurred]; [_heavy prepare]; break;
        case 4: [_selection selectionChanged]; [_selection prepare]; break;
        default: break;
    }
}
