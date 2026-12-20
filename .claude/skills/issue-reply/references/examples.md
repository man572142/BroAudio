# Real replies, by scenario

Verbatim (lightly trimmed) from the maintainer's public replies. Use them for rhythm and phrasing, not as templates to copy word for word. Older links point at the repo's former name `man572142/Bro_Audio`; new links should use `https://github.com/man572142/BroAudio/...`.

---

## Bug confirmed, fix committed, release pending

> Hi! Thanks for reporting this issue.
> You're absolutely right! The **SoundID** wasn't properly assigned when copying and duplicating the entity in **LibraryManager**. Sorry for any inconvenience this may have caused. I've fixed it in [this commit](…) and will be releasing an update soon. In the meantime, you can apply the same changes on your end. Thanks again!

> Thanks for the report! I was able to reproduce the issue and have fixed it in this [commit](…). You can apply the same changes before the official update release.
>
> About this issue, it seems we can't run the save assets process right at project launch. However, for some reason, it works fine in Unity 6. Fortunately, we don't actually need it right now, so it's safe to just remove it.

> Thank you for your report! I've confirmed the bug and fixed it in the following commit: …
>
> I apologize for any inconvenience this may have caused.
> The next update may not be released soon, so if you need the fix right away, you can apply the same change from the commit above. Thank you!

## Bug confirmed, with workaround + a second ("bonus") question

> Wow! Thanks for the details and the example scene, that's super helpful!!
>
> The fade-out issue you described is actually a bug. In the following method: <permalink> Only the fade-in should be set. The fade-out time should apply to the previous BGM, not the new one. I'll fix this and refactor that part in the next update. In the meantime, **you can remove all the fade-outs in this method** to work around it, like this:
> ```csharp
> …
> ```
>
> ---
> As for the fade-in on the first play, that's also something I've planned to add in the next update. For now, you can try the following approach until the feature is released. Thanks!
> ```csharp
> BroAudio.Play(sound)
>   .SetVolume(0f)
>   .OnStart(x => x.SetVolume(1f, fadeInTime));
> ```

## Fix released (short follow-ups)

> Hi! This has been fixed in [v3.2.0](…).
> Thank you so much for reporting it!

> Thanks for the report! Yes, the End clip should be optional.
> This has been fixed in [v2.2.2](…).
> You can now use Chained playback with just Start and Loop clips without any exceptions.
>
> Thanks again for catching this and helping improve this asset!

> Hi! This issue has been fixed in [v3.2.1](…).
>
> Thanks again for the report! I'll close this issue for now, but if it's still happening after the update, just let me know and I'll reopen it.

> Thanks for reporting this and for the detailed explanation! Sorry for the long wait.
> This issue has now been fixed in [commit 20167a8](…). If you encounter any further problems or have more feedback, please let me know.
>
> Thanks again for your help 👊

## Possibly-related fix, asking the reporter to re-check

> @AcceleratorBpk Hi! I received another report that I believe might be the same issue as this one.
>
> The problem was that `AudioSource.timeSample` didn't reset to 0 or stay on the last sample as expected, causing the audio player to never stop playing and recycle properly due to the incorrect endpoint calculation.
>
> This issue has been addressed in the latest update. Would you mind checking again to see if the problem is resolved? Much appreciated! 😃

## Couldn't reproduce — likely cause + ask to verify

> Hi! Sorry for the late reply.
>
> I couldn't reproduce the issue on my end, but I found a likely cause and fixed it in this [commit](…). The next update may still take a few days to release, but if you don't mind, could you apply the same changes on your end and see if it fixes the issue?
>
> I'll also let you know once the update with the fix is out. Thank you so much!

## Couldn't reproduce — structured info request

> Hi,
> Thanks for the detailed report!
>
> I tried to reproduce this. I played a short test tone repeatedly on recycled mixer tracks and measured the output. The first milliseconds came through at full level every time, so the track silencing alone doesn't seem to explain it. I'd like to get closer to your setup. Could you share:
>
> 1. The attached sound. If you meant to attach it, it didn't come through on my end. Could you send it again, or share a download link?
> 2. Unity version, and BroAudio version (search for BroAudioVersion.txt in your project).
> 3. Platform you're running on, and your DSP Buffer Size (Project Settings > Audio)
> 4. The entity's settings in the Library Manager: a screenshot is perfect, especially fade-in, delay, start position, and the playback group.
> 5. How you trigger it: the script snippet that calls BroAudio.Play(...), or the SoundSource component settings if you use that.
>
> Thanks again, this will help a lot in tracking it down!

> Hi! I tested a few different setups, including one similar to yours, but I haven't reproduced the same issue so far.
> I noticed that the audio type of this sound is set to Music. Could you tell me if you also have the [Always Play Music As BGM] option enabled in Preferences? I'm suspecting there might be a conflict between these two settings. It would be helpful if you could try setting it to another audio type to see if it resolves the issue.
>
> Thank you!

## Partial repro, hypothesis, interim advice

> Hi! Thanks for reporting this. I was able to reproduce a similar issue, but I'm not 100% sure if it's the exact same one you're seeing.
>
> It seems that sometimes the audio data isn't fully loaded after Addressables finishes loading the asset. My guess is that it's related to a timing mismatch between the frame update and the dspTime used by the audio thread.
>
> Could you try calling BroAudio.LoadAssetAsync() before playing the sound and see if it helps? … If that fixes the problem, then it's likely the issue I'm describing.
>
> I'm still looking for a proper solution, but using LoadAssetAsync() is still recommended even after this is fixed. The automatic loading behavior is mainly meant as a convenience (and a fallback in case we forget to preload the clip).
>
> Thanks!

## Need more details (vague report)

> Hi there!
>
> Do you use any `.SetVolume()` method or the `SoundVolume` component in your project? If possible, could you provide more details around the issue or record a short video to show me when it happens?
>
> If you'd rather keep your project private, feel free to send me an email ([[EMAIL]]) or DM me (Ami) on our [Discord](https://discord.com/invite/CNWRcc6Zfp). Thank you very much!

## Not a BroAudio bug

> Hi, thank you for reporting this!
> However, I don't think this is actually a bug. The [Scene](…) class is a Unity class, not from BroAudio. The same error can occur if you create your own `Scene` class and implement the [SceneManager.activeSceneChanged](…) event from `UnityEngine.SceneManagement`, even without BroAudio.
>
> I recommend adding namespaces to your scripts, especially the Scene class you were trying to create. This will help the compiler distinguish your code from Unity's when there are classes with the same name. If you need a more straightforward option, you can also delete the entire BroAudio/Demo folder, as it's just the demo. 😂
> Thank you!

## Docs out of date

> Ahhhhh, really sorry about that!
> The setting was moved to the *PlaybackGroup* feature, and I missed updating that section of the docs. It's fixed now, thanks for the heads-up!🙏🙏
>
> The [PlaybackGroup](…) offers a more flexible way to configure CombFilteringTime. You can now control it per **AudioAsset**, **AudioEntity (SoundID)**, or even override it on demand when calling the `Play()` method.
>
> If you'd prefer to configure it just like before PlaybackGroup was introduced, you can use the **Global Playback Group**, which appears as the first field in the **Preferences** window.
> Feel free to adjust the settings there as needed. Thanks again!

## How-to

> You can find the **Spatial (3D Sound)** field in the **Overall** tab of any AudioEntity in the LibraryManager. If you don't see it, click the option icon on the right and check **SpatialSettings**.
>
> After that, just hit the **Create And Open** button to create a spatial setting, and then you'll see the same options as you would on an `AudioSource`! For more details, feel free to check out the [docs here](…). Thank you very much!

## Feature request — planned, no date

> Really appreciate your support!
>
> Sorry, this feature isn't available yet, but I'm definitely planning to add more PlayModes, including the one you mentioned! I don't have a set release date just yet, but I'll let you know as soon as there's any update. Thanks again!

> Thank you for your idea!
> Yes, it makes perfect sense, and in fact, that's one of the main reasons people use audio middlewares like FMOD and Wwise. Both provide this kind of "Interactive Music" feature and do an incredible job at it.
>
> I've been considering implementing this feature in the future, but as you mentioned, it's quite a major feature that would take significant time to develop. Unfortunately, I can't provide an estimate at the moment.
>
> That said, there are some new APIs coming out later this month that can help with scheduling playback and syncing multiple tracks. … Let me know if you're interested and would like an example. Thanks!

## Feature request — good idea, different approach

> Thanks! That's a really good idea.
> But I might try a slightly different approach to achieve it, because if I understood your method correctly, users might have trouble creating a new asset via drag & drop. That's due to how Unity's list behavior works: (sadly) there's no "unselect" action, so once an element is selected, both `_currSelectedAssetIndex` and `ReorderableList.index` won't go back to -1 unless we reopen the window or enter an asset and return.
>
> Maybe a better approach would be to let users drag audio clips directly onto a specific list element (audio asset). Would that work for your use case?

## Feature request — unconvinced, ask use case, upgrade-safe workaround

> If possible, could you describe a bit more about the use case for this feature?
>
> Since the volume is dynamic, accessing this value at different moments may return different results. Plus, aside from trackVolume, there are other volume factors that also affect the final output. My initial thought was that, for most users, this might not provide particularly useful information, and I also wanted to keep the API as simple as possible. That's why I didn't include this feature. Hope that makes sense.😊
>
> If you really need to add this method but don't want it to get overwritten in a future BroAudio update, I'd suggest the following approach:
> 1. …
> 2. …
>
> This adjustment only adds a single line to **AudioPlayer.Volume.cs**, so it should be easier to reapply after an upgrade!
>
> Thanks!

## Deep technical discussion, keeping the design

> Hey!
> I got the same numbers as you: 0.5k vs 0.9k. After further investigation, I found that the GC difference came from a simple event subscription (…). Initially, I suspected it was due to closures, but … After using **DeepProfile**, I realized …
>
> Overall, the GC here is surprisingly higher than I expected, but it seems like a reasonable and unavoidable cost. Considering we don't usually play sounds too frequently (e.g., every frame), I think I'll keep the design as is and focus on optimizing other areas. Hope you understand.
>
> Thanks again for pointing out this issue! I'm really happy we could discuss it. It's been a great learning experience for me too.
> Thank you!😊

## Merging a contributor PR

> Hi! Thanks for the details. The PR looks like a harmless change, and I've tested it across all supported Unity versions of BroAudio (just in case Unity changed the related API).
>
> **Everything works flawlessly**, so I'll go ahead and merge it. Thanks again!

> Ah, thanks! That is a valid and reasonable approach to addressing the issue. Thanks a lot!

## Declining a contributor PR

Step 1 — question before deciding:

> Thanks for this thoughtful contribution and the kind words about Bro Audio.
>
> I've been reviewing the PR, and I wanted to ask: have you tried Unity's built-in EventTrigger component? It can handle pointer events (hover, click, enter, exit, etc.) and allows you to hook up Bro Audio's playback methods directly in the Inspector without needing additional scripts.
>
> Would EventTrigger fulfill your needs here? or if there are specific pain points or workflow you want to improve?

Step 2 — closing:

> Hi! Thank you for your work and the follow-up ideas.
>
> After consideration, I've decided to close this PR. To keep BroAudio consistent with the native Unity experience, I prefer leveraging built-in features rather than adding extra components. This ensures the workflow remains standard and lightweight.
>
> I truly appreciate your time and effort on this! Thanks again 🙏🏻

Long-form version (closing after a reasoned disagreement):

> Hi! Thank you so much for opening this issue and submitting a pull request. Null checks for Unity objects are definitely an interesting topic!
>
> To keep it short: **The way BroAudio handles these cases is actually quite safe. I chose this approach (or coding style) to make the experience between pure C# development and Unity development feel more consistent.** Here are some of my personal thoughts on it.
>
> … (two or three paragraphs of reasoning, with links and one joke about Unity) …
>
> So unfortunately, I'll have to close #21, but I really appreciate your effort in bringing this up.🙏 If I've misunderstood anything or if there's a flaw in my reasoning, I'd really appreciate your input! Thanks again!

## Not ready to accept, needs research

> Thank you for the suggestion, those two examples are really helpful!
>
> To be honest, I didn't consider supporting UPM when I first developed this asset. … So I just followed that at the time😂
>
> … (concerns, each in its own short paragraph) …
>
> The concerns I mentioned above all have potential solutions, but I'll need some more time to dig into this, check more use cases and figure out a solution that doesn't require extra setup for users after adding UPM support, while still letting me develop everything in one place. Thanks again!

## Owning a mistake / crediting the user

> Thanks for the update! I'm really glad the issue is resolved!
>
> About your suggestion: When audio tracks run out and sounds ends up playing directly on the MasterTrack, applying the volume directly to the AudioSource instead. **That's such a great idea!!** Even though AudioSource's volume range is different from AudioMixer's, and it might still lead to unexpected levels, it's definitely way better than having no control at all! Honestly, I feel kinda bad for not thinking of this earlier😅. Huge thanks for this! I'll improve it as soon as possible.

> Oh, sorry! I just realized there's another issue that might be causing you to run out of Audio Tracks.
> … I've fixed this bug in [this commit](…). Before adjusting `MaxRealVoices`, you might want to try applying the same changes from this commit to see if it resolves the issue.
>
> Really sorry for the trouble this has caused😭 the official fix is expected to be released later this week. Thank you very much.

## Follow-up long after

> Hi! Just wanted to let you know that the recently released [v3.2.0](…) update now includes the `IAudioPlayer.GetVolume()` method.
> Sorry it took me so long to finally add this feature.
> Thanks again for your help and feedback back then!

> Hey! Sorry for the long wait. I wanted to give you an update on this issue. The new API I mentioned earlier has been released in the [latest update](…)! It's not exactly what you requested, but it does make it possible to implement this feature.
>
> I might create a template code for this specific feature in the near future, but a full release with a proper GUI and more complete functionality would still take quite a bit of time. The schedule isn't guaranteed at this point, but I'll keep you posted! Thank you!
