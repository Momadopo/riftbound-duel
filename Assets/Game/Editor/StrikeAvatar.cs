using UnityEngine;
using UnityEditor;

namespace Riftbound.Editor
{
    public static class StrikeAvatar
    {
        // The dedicated clips are skeleton-only exports. Reuse the unposed source skeleton
        // so Unity doesn't estimate a new bind pose from each attack's opening stance.
        [MenuItem("Riftbound/Retarget fighter attacks")]
        public static void Apply()
        {
            const string root="Assets/Resources/Characters/";
            var rest=AssetDatabase.LoadAssetAtPath<GameObject>(root+"StrikeRest.fbx");
            var reference=rest.GetComponent<Animator>().avatar;
            if (!reference.isHuman || !reference.isValid) throw new System.Exception("Invalid strike avatar");
            foreach(string guid in AssetDatabase.FindAssets("t:Model",new[]{root+"Anims"}))
            {
                string path=AssetDatabase.GUIDToAssetPath(guid);
                if(!path.Substring((root+"Anims/").Length).Contains("/")) continue;
                var model=(ModelImporter)AssetImporter.GetAtPath(path);
                if(model.sourceAvatar==reference) continue;
                model.avatarSetup=ModelImporterAvatarSetup.CopyFromOther;
                model.sourceAvatar=reference;
                model.SaveAndReimport();
                Debug.Log("Strike reference applied "+path);
            }
        }
    }
}
