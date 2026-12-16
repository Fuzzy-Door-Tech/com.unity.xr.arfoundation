Authored by GPT-6 at the request of @genereddick.
- Co-authored by GPT-6. Simulation implementation.
- Co-authored by GPT-6. Independent review.
- Co-authored by GPT-6 (Codex).
- Co-authored by Claude Fable 5.2. Frame-rate matching assignment.

# FDT AR Foundation patches

This fork starts from the upstream `6.7.1` tag, commit `611c919c5f1d61abb8d2859f49132d496693cb43`, in the public Unity package mirror. The package version is `6.7.1-fdt.2`. Keep the upstream license and copyright notices.

## Persistent XR Simulation sessions

A Single scene load destroys XR Simulation's local-physics environment. A persistent AR session keeps its initialized scanner, which still references the destroyed environment root. Starting plane detection in the destination then throws `MissingReferenceException` from `SimulationEnvironmentScanner.CreateMeshColliders`.

The patch rebuilds a missing environment during scene completion, before destination `Start`. The session also checks its environment when a stopped session starts again. The scanner retains its identity, native buffers, and registered consumers. Mesh/input subsystems and other providers retain their identities. A healthy environment survives an additive load without a reset.

Image and bounding-box discovery re-enumerate a replacement environment. Delivered old value IDs become removals; additions that no consumer received do not. Delayed discovery work belongs to its environment generation. Editor mesh publication coalesces setup/reset requests and drops obsolete roots or subsystem instances.

Each changed production region is marked `FDT patch`. Physical ARKit provider code, loader selection, product scenes, and device defaults are unchanged.

## Allocation and lifetime review

Scene observation owns one cached delegate per simulation provider. The Editor mesh publisher owns one cached callback per mesh helper. Image discovery retains one delivery record per environment image because destroyed Unity components cannot provide removal IDs. Removal buffers retain capacity and grow only when outstanding removals plus the next environment require it. These reservations avoid new closures, repeated metadata inspection, and loader/manager reconstruction.

Environment instantiation and the existing vendor discovery/mesh generation paths allocate. Native scan buffers are reused. Review measured allocation evidence separately; this patch makes no zero-allocation or device frame-time claim.

## Validation

Use the target application's exact installed Editor, its XR Simulation loader, and an isolated PlayMode scene. Add `com.unity.xr.arfoundation` to that test project's `testables` to expose the package fixtures. Run `UnityEngine.XR.Simulation.Tests.FdtSimulationLifecycleTests` in PlayMode. The fixture performs three Single loads and checks destination Start, the retained scanner, live native mesh/input identities, a disabled consumer, additive loading, and restarting a stopped session after scene replacement.

Run `SimulationImageTrackingTests`, `SimulationEnvironmentTestFixture`, and `SimulationCameraTestFixture` for adjacent vendor behavior. The ViewScreenMaster companion fixture `XrSimulationSceneTransitionTests` exercises its actual persistent-rig installer callback and keeps the real `ARMeshManager` and `ARInputManager` references live.

Windows native Editor execution does not establish Mac Editor or compiled-player behavior. Mac reproduction, ARKit device smoke checks, and any new use of XR Simulation in standalone players need separate evidence.

## Added trackable initialization


The manager invokes both its own hook and the added trackable's hook before publishing changes, matching its existing update path. Previously it skipped the trackable hook on additions. Static simulated probes therefore had valid provider descriptors but no initialized custom cubemap or placement type. ARKit can also deliver an initial addition without an immediate update.

The fix adds one virtual callback per added trackable. It adds no collection, closure, texture copy, timer, or per-frame analysis. The existing trackable initializer may create its owned vendor texture wrapper and configure renderer state at first discovery; that intended work is no longer deferred until a later update. This changes a shared lifecycle seam, so device first-frame behavior still needs hardware coverage.

Run `FdtAddedProbeInitializationTests` in a fresh graphics-enabled PlayMode process. The first addition must expose a valid descriptor, custom cubemap, and automatic placement type in the change notification. Idle frames must retain the same wrapper. The ViewScreenMaster companion `XrSimulationProbeScanTests` additionally checks the actual Scan sender, publication, and stop/restart.

Manual registration also sets the provider data before registering the trackable with the spawner. Registering under the initial invalid ID retained the wrong entry and could assert when the next Scan helper was created. This adds one struct assignment before registration; the existing pose/application path remains intact. `FdtManualProbeRegistrationTests` checks two distinct provider identities without a native subsystem.

## Environment probe ownership and inactive prefabs

Review of the first-addition fix found two lifetime gaps. ReflectionProbe dependencies can be initialized before Awake without activating an inactive debug prefab. Such a never-active object does not receive Unity's OnDestroy callback, so it records geometry/placement and defers owned wrapper creation until Awake. Activation applies the retained provider data without requiring another provider update. Already-awakened probes retain their wrapper while disabled.

Destruction disposes the probe's owned updatable texture and calls the base trackable destruction path. It clears the renderer assignment only when it still references that owned texture. Foreign assigned textures are not destroyed. Clearing a renderer assignment no longer creates a second wrapper; ownership remains with the retained updatable texture. Metadata changes still follow the vendor's existing replacement behavior.

These changes add no timer, pooling layer, capture, copy, or recurring allocation. Existing vendor wrapper creation remains an explicit framework boundary. Editor identity/destruction assertions do not establish native ARKit provider retention through asynchronous GPU copies, native-memory peaks, or device frame times.

Run `AddedProbe_InitializesItsTextureBeforeChanged_AndRetainsItWhileIdle` and `InactiveDebugPrefab_PublishesDataWithoutActivation_ThenInitializesOnActivation` in separate fresh graphics-enabled processes. Run `FdtEnvironmentProbeTextureLifetimeTests`, `FdtManualProbeRegistrationTests`, and `TrackableSpawnerTests` with graphics. Repeat with a Null device: rendering cases must explicitly ignore, while registration/spawner cases execute. The lifetime fixture checks owned Unity texture destruction without UnloadUnusedAssets, retained identity after clearing an assignment, and survival of borrowed Unity texture objects. It does not measure native GPU memory or prove native provider leases.

Never-active probes also skip the base trackable destruction callback. Provider removal, pending removal, and probe-manager teardown now release their spawner registrations explicitly. Deferred callbacks match the registered instance so a reused provider ID is safe. Objects explicitly retained with destroyOnRemoval=false keep their existing registration and lifetime. The removal path adds dictionary lookups and value-type keys, with no new collection, delegate, polling, or texture work.

Run `FdtTrackableRemovalTests` with graphics or Null. Its synthetic provider drives the real manager Update/removal path and checks externally destroyed inactive probes, deferred destruction, provider ID reuse, retained objects, and actual environment-probe-manager teardown before any global ResetInstance. The texture lifetime fixture also checks pending removal and reuse before resetting the spawner.

## Continuing updates after external destruction

The manager and spawner can retain a destroyed trackable while the provider continues reporting its ID. Never-active objects skip Unity's OnDestroy callback. A provider update previously accessed the destroyed component's transform through SetSessionRelativeDataAndPose.

The manager now replaces a destroyed cached instance and clears its pending-add record. The spawner retires the exact stale registration before recreating the component under the provider ID. Live instances keep the existing update path. This adds liveness checks and reuses the existing creation path; it adds no timer, collection, delegate, or allocation on healthy updates. Recreating an externally destroyed object necessarily uses the existing GameObject and component allocation path.

Run FdtTrackableRemovalTests in PlayMode. The synthetic provider reproduces the old exception after destroying a never-active probe, then verifies a live replacement, its applied pose, one spawner registration, and subsequent provider removal. The fixture also covers an externally destroyed active probe. The regression reproduces the reported call chain; the device report does not identify the trackable subtype, so ARKit device verification remains required.

## Texture descriptor shrink in NoSwapchainStrategy

`NoSwapchainStrategy` resizes its texture wrappers when a provider's descriptor count changes. On a shrink, upstream's dispose loop started at the new length and stopped at the copied count. The copied count is never larger than the new length, so the loop never ran and the dropped wrappers kept their external Unity textures. The ARKit occlusion and camera providers use this strategy, so every shrink, such as occlusion going from four textures to two, leaked the dropped textures. Upstream 6.7.0 and 6.7.1 have the same loop.

The fix disposes the wrappers from the copied count to the old length. Copied wrappers are kept. It adds no allocation, collection or per-frame work.

Run `FdtNoSwapchainStrategyTests` in PlayMode with a graphics device. It drives the strategy through descriptor counts 4, 2, 4 and 0, and checks that every dropped texture is destroyed once and every kept texture stays alive and keeps its identity. A Null graphics device ignores the test. The test does not measure native GPU memory or the ARKit provider's descriptor sequence on a device.

## Frame-rate matching assigns only on a change

While frame-rate matching is on, upstream `ARSession.Update` assigned `Application.targetFrameRate` and `QualitySettings.vSyncCount` on every frame. On iOS, each assignment makes the Unity player re-apply its display-link rate, even when the value is the same.

One Scout device trace at 4K 24 fps on a 120 Hz panel shows the effect. With matching on, the rate re-application ran on every frame. The display link's own timestamps stayed exactly 5 refreshes apart, but every second callback arrived about one refresh (7.4 ms) late, so the frame loop woke at alternating intervals of 4 and 6 refreshes (33 ms and 50 ms). With matching off, the re-application did not run and no callback was late. The cause is inferred from this correlation in one trace. It is not proven by a controlled device test.

The patch reads the current values and assigns only when they differ. `ARSession` still corrects the rate on the next frame if other code changes it, and still follows a change in the session's rate. `m_WasFrameRateSet` is set as before, so `OnDisable` restores the values cached in `OnEnable`. The patch adds two property reads per frame and no allocation.

No automated test covers this patch. Setting a property to its current value has no effect that managed code can observe, and XR Simulation does not support frame-rate matching, so the path does not run without an ARKit device. Validate on a device: record a Scout Diagnostics Session at 4K 24 fps with **Sync ARKit FPS to Unity FPS** on. In `display-cadence-trace.csv`, the `callback_entry_s` gaps must be 5 refreshes and not alternate 4 and 6, and kind 3 rows must appear only when the rate changes. This check is not yet run.
