using System;
using System.IO;
using UnityEditor;

namespace Riftbound.Editor
{
    /// <summary>
    /// Import rules for the Mixamo fighters in Assets/Resources/Characters (one skinned model per hero) and the
    /// shared clips in Characters/Anims (skeleton only). Everything is Humanoid so any clip drives any body.
    /// The simulation moves fighters, so horizontal root motion is never baked into a pose: MixamoRig runs the
    /// Animator without root motion and the extracted root travel is discarded. Clips that leave the ground
    /// (jump, fall, flying kick) also keep their vertical root travel out of the pose: the simulation owns height.
    /// </summary>
    public sealed class MixamoImport : AssetPostprocessor
    {
        private const string Folder = "Assets/Resources/Characters/";
        private static readonly string[] Loops = { "Idle", "Jog", "JogBack", "StrafeLeft", "StrafeRight", "Sprint", "Fall" };
        private static readonly string[] Airborne = { "JumpUp", "Fall", "Dive" };

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder + "Maps/", StringComparison.Ordinal))
                return;
            var texture = (TextureImporter)assetImporter;
            if (assetPath.EndsWith("Normal.png", StringComparison.Ordinal))
                texture.textureType = TextureImporterType.NormalMap;
            texture.maxTextureSize = 2048;
        }

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Folder, StringComparison.Ordinal))
                return;
            var model = (ModelImporter)assetImporter;
            bool clipsOnly = assetPath.Contains("/Anims/");
            model.animationType = ModelImporterAnimationType.Human;
            if(model.sourceAvatar==null) model.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            model.importAnimation = clipsOnly;
            model.importCameras = false;
            model.importLights = false;
            model.importBlendShapes = !clipsOnly;
            model.importVisibility = false;
            model.materialImportMode = clipsOnly ? ModelImporterMaterialImportMode.None : ModelImporterMaterialImportMode.ImportStandard;
            model.materialLocation = ModelImporterMaterialLocation.InPrefab;
            model.animationCompression = ModelImporterAnimationCompression.Optimal;
            model.isReadable = false;
        }

        private void OnPreprocessAnimation()
        {
            if (!assetPath.StartsWith(Folder + "Anims/", StringComparison.Ordinal))
                return;
            var model = (ModelImporter)assetImporter;
            string name = Path.GetFileNameWithoutExtension(assetPath);
            var clips = model.defaultClipAnimations;
            foreach (var clip in clips)
            {
                clip.name = name;
                clip.loopTime = Array.IndexOf(Loops, name) >= 0;
                clip.lockRootRotation = true;
                clip.keepOriginalOrientation = true;
                clip.lockRootHeightY = Array.IndexOf(Airborne, name) < 0;
                clip.keepOriginalPositionY = true;
                clip.lockRootPositionXZ = false;
                clip.keepOriginalPositionXZ = true;
            }
            model.clipAnimations = clips;
        }
    }
}
