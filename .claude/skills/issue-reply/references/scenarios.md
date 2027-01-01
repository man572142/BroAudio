# Scenarios

One section per scenario: the moves, in order, then real replies by the maintainer, trimmed to the length a draft should have. Read only your scenario's section. Imitate the rhythm; write fresh sentences.

## Bug fixed, release pending

Thanks → plain confirmation → link the fix commit → "apply the same changes on your end" until the update → short apology → thanks. Add a workaround snippet when the commit is awkward to apply by hand.

> Hi! Thanks for reporting this issue.
> The **SoundID** wasn't properly assigned when copying and duplicating the entity in **LibraryManager**. Sorry for any inconvenience this may have caused. I've fixed it in [this commit](…) and will be releasing an update soon. In the meantime, you can apply the same changes on your end. Thanks again!

> Thank you for your report! I've confirmed the bug and fixed it in the following commit: …
> The next update may not be released soon, so if you need the fix right away, you can apply the same change from the commit above. Thank you!

> The fade-out issue you described is actually a bug. I'll fix it in the next update. In the meantime, **you can remove all the fade-outs in this method** to work around it, like this:
> ```csharp
> …
> ```

## Bug fix released

Name the version with its release link → thanks → offer to reopen if it persists. A related report elsewhere may be the same bug: ask the reporter to re-check.

> Hi! This has been fixed in [v3.2.0](…).
> Thank you so much for reporting it!

> Hi! This issue has been fixed in [v3.2.1](…).
> Thanks again for the report! I'll close this issue for now, but if it's still happening after the update, just let me know and I'll reopen it.

> @AcceleratorBpk Hi! I received another report that I believe might be the same issue as this one. It has been addressed in the latest update. Would you mind checking again to see if the problem is resolved? Much appreciated! 😃

## Can't reproduce / need info

Say what was tried (only if it was actually tried) → a hedged hypothesis, if any → numbered list of exactly what's needed → thanks. For private projects, offer the private channel from SKILL.md.

> Hi! I tested a few different setups, including one similar to yours, but I haven't reproduced the same issue so far.
> I noticed that the audio type of this sound is set to Music. Could you tell me if you also have the [Always Play Music As BGM] option enabled in Preferences? I'm suspecting there might be a conflict between these two settings.
>
> Thank you!

> Hi! Sorry for the late reply.
> I couldn't reproduce the issue on my end, but I found a likely cause and fixed it in this [commit](…). If you don't mind, could you apply the same changes on your end and see if it fixes the issue? I'll also let you know once the update with the fix is out. Thank you so much!

> Could you share:
> 1. Unity version, and BroAudio version (search for BroAudioVersion.txt in your project).
> 2. The entity's settings in the Library Manager: a screenshot is perfect.
> 3. How you trigger it: the script snippet that calls `BroAudio.Play(...)`, or the SoundSource component settings.
>
> Thanks again, this will help a lot in tracking it down!

## Not a BroAudio bug

"I don't think this is actually a bug" → one-sentence cause with a link → the concrete fix → thanks. A light joke is fine.

> Hi, thank you for reporting this!
> However, I don't think this is actually a bug. The [Scene](…) class is a Unity class, not from BroAudio. I recommend adding namespaces to your scripts. You can also just delete the BroAudio/Demo folder, as it's just the demo. 😂
> Thank you!

## Docs gap or moved setting

Quick apology → where it is now → note the docs are fixed (only once they are).

> Ah, really sorry about that!
> The setting was moved to the *PlaybackGroup* feature, and I missed updating that section of the docs. It's fixed now, thanks for the heads-up!🙏
> If you'd prefer to configure it just like before, you can use the **Global Playback Group**, the first field in the **Preferences** window. Thanks again!

## How-to

Direct steps with **bold** UI labels → docs link → thanks.

> You can find the **Spatial** field in the **Overall** tab of any AudioEntity in the LibraryManager. If you don't see it, click the option icon on the right and check **SpatialSettings**. Then hit **Create And Open**, and you'll see the same options as on an `AudioSource`. More details in the [docs](…). Thank you very much!

## Feature request, planned

Appreciation → "not available yet, but I'm planning to…" → no date → interim workaround if one exists → thanks.

> Really appreciate your support!
> Sorry, this feature isn't available yet, but I'm definitely planning to add more PlayModes, including the one you mentioned! I don't have a set release date just yet, but I'll let you know as soon as there's any update. Thanks again!

> Thanks! That's a really good idea.
> But I might try a slightly different approach: let users drag audio clips directly onto a specific audio asset. Would that work for your use case?

## Feature request, unconvinced

Ask for the use case first → the design reason in a sentence or two (simple API, Unity-native) → "Hope that makes sense.😊" → an upgrade-safe workaround.

> If possible, could you describe a bit more about the use case for this feature?
> Since the volume is dynamic, this value may differ from moment to moment, and I'd like to keep the API as simple as possible. Hope that makes sense.😊
> If you really need it, adding this one line to **AudioPlayer.Volume.cs** should be easy to reapply after an upgrade: …
> Thanks!

## Merge a contributor PR

What was checked (only if it was) → **bold** verdict → merge → thanks.

> Hi! Thanks for the details. The PR looks like a harmless change, and I've tested it across all supported Unity versions of BroAudio.
> **Everything works flawlessly**, so I'll go ahead and merge it. Thanks again!

> Ah, thanks! That is a valid and reasonable approach to addressing the issue. Thanks a lot!

## Decline a contributor PR

Usually two replies. First, ask whether a built-in alternative covers the need. Then close: genuine thanks → the reason (Unity-native, lightweight, Asset Store rules) → invite pushback → 🙏.

> Thanks for this thoughtful contribution and the kind words about Bro Audio.
> Have you tried Unity's built-in EventTrigger component? It handles pointer events and lets you hook up BroAudio's playback methods in the Inspector without extra scripts. Would that fulfill your needs here?

> Hi! Thank you for your work and the follow-up ideas.
> After consideration, I've decided to close this PR. To keep BroAudio consistent with the native Unity experience, I prefer leveraging built-in features rather than adding extra components.
> I truly appreciate your time and effort on this! Thanks again 🙏🏻

> So unfortunately, I'll have to close #21, but I really appreciate your effort in bringing this up.🙏 If I've misunderstood anything or if there's a flaw in my reasoning, I'd really appreciate your input! Thanks again!

## Late follow-up

"Just wanted to let you know" → what shipped, with link → apologize for the wait → thanks for the original help.

> Hi! Just wanted to let you know that the recently released [v3.2.0](…) update now includes the `IAudioPlayer.GetVolume()` method.
> Sorry it took me so long to finally add this feature.
> Thanks again for your help and feedback back then!
