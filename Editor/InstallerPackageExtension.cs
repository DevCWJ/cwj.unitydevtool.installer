using UnityEditor;
using UnityEditor.PackageManager.UI;
using UnityEngine;
using UnityEngine.UIElements;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace CWJ.UnityDevToolSetup
{
    internal sealed class InstallerPackageExtension : IPackageManagerExtension
    {
        private const string InstallerId = "com.cwj.unitydevtool.installer";
        private const string Repository = "https://github.com/DevCWJ/cwj.unitydevtool.installer";
        private VisualElement _root;
        private bool _selected;

        [InitializeOnLoadMethod]
        private static void Register()
        {
            PackageManagerExtensions.RegisterExtension(new InstallerPackageExtension());
        }

        public VisualElement CreateExtensionUI()
        {
            _root = new VisualElement();
            _root.style.flexDirection = FlexDirection.Row;
            _root.style.flexWrap = Wrap.Wrap;
            _root.Add(new Button(() => Application.OpenURL(InstallerSource.WebUrl() ?? Repository))
            {
                name = "cwj-installer-github", text = "Repository",
                style = { width = 80, flexShrink = 0, height = 22, marginLeft = 11, marginRight = 6 }
            });
            _root.Add(new Button(SetupWindow.Open)
            {
                text = "Open UnityDevTool Installer", style = { height = 22, marginLeft = 0 }
            });
            UpdateVisibility();
            return _root;
        }

        public void OnPackageSelectionChange(PackageInfo packageInfo)
        {
            _selected = packageInfo?.name == InstallerId;
            UpdateVisibility();
        }

        public void OnPackageRemoved(PackageInfo packageInfo)
        {
            if (packageInfo?.name == InstallerId)
                OnPackageSelectionChange(null);
        }

        public void OnPackageAddedOrUpdated(PackageInfo packageInfo) { }

        private void UpdateVisibility()
        {
            if (_root != null)
                _root.style.display = _selected ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
