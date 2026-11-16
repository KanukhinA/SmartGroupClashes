using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using IOPath = System.IO.Path;

using Autodesk.Navisworks.Api;
using Autodesk.Navisworks.Api.Clash;
using NavisworksApplication = Autodesk.Navisworks.Api.Application;

namespace SmartGroupClashes.ViewModels
{
    /// <summary>
    /// Главная ViewModel для панели группировки коллизий.
    /// </summary>
    public class SmartGroupClashesViewModel : ViewModelBase
    {
        private string _filterText = string.Empty;
        private GroupingModeOption _selectedGroupBy;
        private GroupingModeOption _selectedThenBy;
        private GroupingModeOption _selectedThirdBy;
        private bool _keepExistingGroups;
        private bool _skipFixedGroups = true;
        private bool _includeSinglePipeExclusion = true;
        private string _exclusionDistanceMmText = PipeExclusionRule.DefaultDistanceMm.ToString(CultureInfo.InvariantCulture);
        private string _pipeSizeLimitMmText = PipeExclusionRule.DefaultSizeLimitMm.ToString(CultureInfo.InvariantCulture);
        private string _ductSizeLimitMmText = PipeExclusionRule.DefaultSizeLimitMm.ToString(CultureInfo.InvariantCulture);
        private string _cableTraySizeLimitMmText = PipeExclusionRule.DefaultSizeLimitMm.ToString(CultureInfo.InvariantCulture);
        private string _boxSizeLimitMmText = PipeExclusionRule.DefaultSizeLimitMm.ToString(CultureInfo.InvariantCulture);
        private string _exclusionConfigurationStatus = string.Empty;
        private bool _analyzeNewStatus = true;
        private bool _analyzeActiveStatus = true;
        private bool _analyzeReviewedStatus = true;
        private bool _analyzeApprovedStatus = true;
        private bool _analyzeResolvedStatus;
        private string _customPropertyStage1A = string.Empty;
        private string _customPropertyStage1B = string.Empty;
        private string _customPropertyStage2A = string.Empty;
        private string _customPropertyStage2B = string.Empty;
        private string _customPropertyStage3A = string.Empty;
        private string _customPropertyStage3B = string.Empty;
        private string _selectedTestsCountText = "Выбрано тестов: 0";
        private string _selectedTestDisplayName = string.Empty;
        private string _selectionAName = string.Empty;
        private string _selectionBName = string.Empty;
        private bool _canGroup;
        private bool _canUngroup;
        private bool _areComboBoxesEnabled;
        private bool _isApplyingSettings;
        private string _loadedSettingsDocumentKey;
        private string _testsLoadError = string.Empty;
        private string _testsLoadStatus = string.Empty;
        private Document _subscribedDocument;
        private DocumentClashTests _subscribedTests;
        private bool _refreshPending;
        private bool _isReloading;

        private readonly List<ClashTestTreeNode> _allTreeRoots = new List<ClashTestTreeNode>();

        /// <summary>Создаёт ViewModel, заполняет коллекции и подписывается на события документа.</summary>
        public SmartGroupClashesViewModel()
        {
            ClashTests = new ObservableCollection<ClashTestItemViewModel>();
            ClashTestTree = new ObservableCollection<ClashTestTreeNode>();
            GroupByList = new ObservableCollection<GroupingModeOption>();
            GroupThenList = new ObservableCollection<GroupingModeOption>();
            GroupThirdList = new ObservableCollection<GroupingModeOption>();
            CustomPropertySuggestions = new ObservableCollection<string>();

            foreach (string suggestion in GroupingFunctions.DefaultCustomPropertyDisplayNameSuggestions)
            {
                CustomPropertySuggestions.Add(suggestion);
            }

            GroupCommand = new RelayCommand(ExecuteGroup, () => CanGroup);
            UngroupCommand = new RelayCommand(ExecuteUngroup, () => CanUngroup);
            ExcludePipeClashesCommand = new RelayCommand(ExecuteExcludePipeClashes,
                () => CanUngroup && IsExclusionDistanceValid && IsExclusionSizeLimitValid);
            SaveSettingsCommand = new RelayCommand(ExecuteSaveSettings);
            SaveExclusionConfigurationCommand = new RelayCommand(ExecuteSaveExclusionConfiguration);
            LoadExclusionConfigurationCommand = new RelayCommand(ExecuteLoadExclusionConfiguration);
            SelectAllTestsCommand = new RelayCommand(ExecuteSelectAll);
            ClearSelectionCommand = new RelayCommand(ExecuteClearSelection);
            ExpandTreeCommand = new RelayCommand(() => SetTreeExpanded(true));
            CollapseTreeCommand = new RelayCommand(() => SetTreeExpanded(false));
            RefreshTestsCommand = new RelayCommand(RegisterChanges);

            RegisterChanges();

        }

        #region Коллекции

        /// <summary>Тесты коллизий текущего документа.</summary>
        public ObservableCollection<ClashTestItemViewModel> ClashTests { get; }

        /// <summary>Видимые ветви проверок, сгруппированных по паре разделов в начале имени.</summary>
        public ObservableCollection<ClashTestTreeNode> ClashTestTree { get; }

        public string TestsLoadError
        {
            get { return _testsLoadError; }
            private set { SetProperty(ref _testsLoadError, value); }
        }

        public string TestsLoadStatus
        {
            get { return _testsLoadStatus; }
            private set { SetProperty(ref _testsLoadStatus, value); }
        }

        /// <summary>Варианты режима «Группировать по».</summary>
        public ObservableCollection<GroupingModeOption> GroupByList { get; }

        /// <summary>Варианты режима «Затем по».</summary>
        public ObservableCollection<GroupingModeOption> GroupThenList { get; }

        /// <summary>Варианты режима «И затем по».</summary>
        public ObservableCollection<GroupingModeOption> GroupThirdList { get; }

        /// <summary>Подсказки для полей «Своё свойство».</summary>
        public ObservableCollection<string> CustomPropertySuggestions { get; }

        #endregion

        #region Свойства

        /// <summary>Текст фильтра для поиска тестов.</summary>
        public string FilterText
        {
            get { return _filterText; }
            set
            {
                if (SetProperty(ref _filterText, value))
                {
                    RefreshClashTestTree();
                }
            }
        }

        /// <summary>Выбранный режим первого уровня группировки.</summary>
        public GroupingModeOption SelectedGroupBy
        {
            get { return _selectedGroupBy; }
            set
            {
                if (SetProperty(ref _selectedGroupBy, value))
                {
                    OnGroupingModeChanged();
                }
            }
        }

        /// <summary>Выбранный режим второго уровня группировки.</summary>
        public GroupingModeOption SelectedThenBy
        {
            get { return _selectedThenBy; }
            set
            {
                if (SetProperty(ref _selectedThenBy, value))
                {
                    OnGroupingModeChanged();
                }
            }
        }

        /// <summary>Выбранный режим третьего уровня группировки.</summary>
        public GroupingModeOption SelectedThirdBy
        {
            get { return _selectedThirdBy; }
            set
            {
                if (SetProperty(ref _selectedThirdBy, value))
                {
                    OnGroupingModeChanged();
                }
            }
        }

        /// <summary>Сохранять существующие группы.</summary>
        public bool KeepExistingGroups
        {
            get { return _keepExistingGroups; }
            set
            {
                if (SetProperty(ref _keepExistingGroups, value))
                {
                    OnSettingChanged();
                }
            }
        }

        /// <summary>Пропускать группы, где все пересечения исправлены.</summary>
        public bool SkipFixedGroups
        {
            get { return _skipFixedGroups; }
            set
            {
                if (SetProperty(ref _skipFixedGroups, value))
                {
                    OnSettingChanged();
                }
            }
        }

        /// <summary>Утверждать коллизию изолированного малого элемента ВИС с элементом модели ВИС.</summary>
        public bool IncludeSinglePipeExclusion
        {
            get { return _includeSinglePipeExclusion; }
            set
            {
                if (SetProperty(ref _includeSinglePipeExclusion, value)) OnSettingChanged();
            }
        }

        /// <summary>Общий порог расстояния для пары элементов и радиуса поиска соседей, в миллиметрах.</summary>
        public string ExclusionDistanceMmText
        {
            get { return _exclusionDistanceMmText; }
            set
            {
                if (SetProperty(ref _exclusionDistanceMmText, value))
                {
                    OnPropertyChanged(nameof(IsExclusionDistanceValid));
                    OnPropertyChanged(nameof(ExclusionDistanceError));
                    ExcludePipeClashesCommand?.RaiseCanExecuteChanged();
                    OnSettingChanged();
                }
            }
        }

        public bool IsExclusionDistanceValid
        {
            get { double distance; return PipeExclusionRule.TryParseDistanceMm(_exclusionDistanceMmText, out distance); }
        }

        public string ExclusionDistanceError => IsExclusionDistanceValid ? string.Empty
            : "Введите положительное расстояние в мм, например 200 или 150,5.";

        public string ExclusionConfigurationStatus
        {
            get { return _exclusionConfigurationStatus; }
            private set { SetProperty(ref _exclusionConfigurationStatus, value); }
        }

        public string PipeSizeLimitMmText
        {
            get { return _pipeSizeLimitMmText; }
            set { SetSizeLimit(ref _pipeSizeLimitMmText, value, nameof(PipeSizeLimitMmText)); }
        }

        public string DuctSizeLimitMmText
        {
            get { return _ductSizeLimitMmText; }
            set { SetSizeLimit(ref _ductSizeLimitMmText, value, nameof(DuctSizeLimitMmText)); }
        }

        public string CableTraySizeLimitMmText
        {
            get { return _cableTraySizeLimitMmText; }
            set { SetSizeLimit(ref _cableTraySizeLimitMmText, value, nameof(CableTraySizeLimitMmText)); }
        }

        public string BoxSizeLimitMmText
        {
            get { return _boxSizeLimitMmText; }
            set { SetSizeLimit(ref _boxSizeLimitMmText, value, nameof(BoxSizeLimitMmText)); }
        }

        private void SetSizeLimit(ref string field, string value, string propertyName)
        {
            if (!SetProperty(ref field, value, propertyName)) return;
            OnPropertyChanged(nameof(IsExclusionSizeLimitValid));
            OnPropertyChanged(nameof(ExclusionSizeLimitError));
            ExcludePipeClashesCommand?.RaiseCanExecuteChanged();
            OnSettingChanged();
        }

        private bool TryReadSizeLimits(out MepSizeLimits limits)
        {
            return MepSizeLimits.TryParse(_pipeSizeLimitMmText, _ductSizeLimitMmText,
                _cableTraySizeLimitMmText, _boxSizeLimitMmText, out limits);
        }

        public bool IsExclusionSizeLimitValid
        {
            get { MepSizeLimits limits; return TryReadSizeLimits(out limits); }
        }

        public string ExclusionSizeLimitError
        {
            get
            {
                var errors = new List<string>();
                string[] names = { "Трубы", "Воздуховоды", "Лотки", "Короба" };
                string[] values = { _pipeSizeLimitMmText, _ductSizeLimitMmText, _cableTraySizeLimitMmText, _boxSizeLimitMmText };
                for (int i = 0; i < names.Length; i++)
                {
                    double ignored;
                    if (!PipeExclusionRule.TryParseSizeLimitMm(values[i], out ignored))
                        errors.Add(names[i] + ": введите положительный размер в мм, например 50 или 100,5.");
                }
                return string.Join("\n", errors);
            }
        }

        /// <summary>Группировать пересечения со статусом «Новые».</summary>
        public bool AnalyzeNewStatus
        {
            get { return _analyzeNewStatus; }
            set
            {
                if (SetProperty(ref _analyzeNewStatus, value))
                {
                    OnSettingChanged();
                }
            }
        }

        /// <summary>Группировать пересечения со статусом «Активные».</summary>
        public bool AnalyzeActiveStatus
        {
            get { return _analyzeActiveStatus; }
            set
            {
                if (SetProperty(ref _analyzeActiveStatus, value))
                {
                    OnSettingChanged();
                }
            }
        }

        /// <summary>Группировать пересечения со статусом «Проверенные».</summary>
        public bool AnalyzeReviewedStatus
        {
            get { return _analyzeReviewedStatus; }
            set
            {
                if (SetProperty(ref _analyzeReviewedStatus, value))
                {
                    OnSettingChanged();
                }
            }
        }

        /// <summary>Группировать пересечения со статусом «Утверждённые».</summary>
        public bool AnalyzeApprovedStatus
        {
            get { return _analyzeApprovedStatus; }
            set
            {
                if (SetProperty(ref _analyzeApprovedStatus, value))
                {
                    OnSettingChanged();
                }
            }
        }

        /// <summary>Группировать пересечения со статусом «Устранённые».</summary>
        public bool AnalyzeResolvedStatus
        {
            get { return _analyzeResolvedStatus; }
            set
            {
                if (SetProperty(ref _analyzeResolvedStatus, value))
                {
                    OnSettingChanged();
                }
            }
        }

        /// <summary>Параметр (A) первого уровня «Своё свойство».</summary>
        public string CustomPropertyStage1A
        {
            get { return _customPropertyStage1A; }
            set { SetProperty(ref _customPropertyStage1A, value ?? string.Empty); }
        }

        /// <summary>Параметр (B) первого уровня «Своё свойство».</summary>
        public string CustomPropertyStage1B
        {
            get { return _customPropertyStage1B; }
            set { SetProperty(ref _customPropertyStage1B, value ?? string.Empty); }
        }

        /// <summary>Параметр (A) второго уровня «Своё свойство».</summary>
        public string CustomPropertyStage2A
        {
            get { return _customPropertyStage2A; }
            set { SetProperty(ref _customPropertyStage2A, value ?? string.Empty); }
        }

        /// <summary>Параметр (B) второго уровня «Своё свойство».</summary>
        public string CustomPropertyStage2B
        {
            get { return _customPropertyStage2B; }
            set { SetProperty(ref _customPropertyStage2B, value ?? string.Empty); }
        }

        /// <summary>Параметр (A) третьего уровня «Своё свойство».</summary>
        public string CustomPropertyStage3A
        {
            get { return _customPropertyStage3A; }
            set { SetProperty(ref _customPropertyStage3A, value ?? string.Empty); }
        }

        /// <summary>Параметр (B) третьего уровня «Своё свойство».</summary>
        public string CustomPropertyStage3B
        {
            get { return _customPropertyStage3B; }
            set { SetProperty(ref _customPropertyStage3B, value ?? string.Empty); }
        }

        /// <summary>Текст счётчика выбранных тестов.</summary>
        public string SelectedTestsCountText
        {
            get { return _selectedTestsCountText; }
            private set { SetProperty(ref _selectedTestsCountText, value); }
        }

        /// <summary>Имя последнего выбранного теста.</summary>
        public string SelectedTestDisplayName
        {
            get { return _selectedTestDisplayName; }
            private set { SetProperty(ref _selectedTestDisplayName, value); }
        }

        /// <summary>Описание выбора A последнего выбранного теста.</summary>
        public string SelectionAName
        {
            get { return _selectionAName; }
            private set { SetProperty(ref _selectionAName, value); }
        }

        /// <summary>Описание выбора B последнего выбранного теста.</summary>
        public string SelectionBName
        {
            get { return _selectionBName; }
            private set { SetProperty(ref _selectionBName, value); }
        }

        /// <summary>Доступна ли кнопка «Группировать».</summary>
        public bool CanGroup
        {
            get { return _canGroup; }
            private set
            {
                if (SetProperty(ref _canGroup, value))
                {
                    GroupCommand?.RaiseCanExecuteChanged();
                }
            }
        }

        /// <summary>Доступна ли кнопка «Разгруппировать».</summary>
        public bool CanUngroup
        {
            get { return _canUngroup; }
            private set
            {
                if (SetProperty(ref _canUngroup, value))
                {
                    UngroupCommand?.RaiseCanExecuteChanged();
                    ExcludePipeClashesCommand?.RaiseCanExecuteChanged();
                }
            }
        }

        /// <summary>Доступны ли комбобоксы режимов группировки.</summary>
        public bool AreComboBoxesEnabled
        {
            get { return _areComboBoxesEnabled; }
            private set { SetProperty(ref _areComboBoxesEnabled, value); }
        }

        /// <summary>Видимость панели параметров «Своё свойство» (первый уровень).</summary>
        public bool IsCustomPropertyStage1Visible
        {
            get { return GetSelectedMode(_selectedGroupBy) == GroupingMode.CustomProperty; }
        }

        /// <summary>Видимость панели параметров «Своё свойство» (второй уровень).</summary>
        public bool IsCustomPropertyStage2Visible
        {
            get { return GetSelectedMode(_selectedThenBy) == GroupingMode.CustomProperty; }
        }

        /// <summary>Видимость панели параметров «Своё свойство» (третий уровень).</summary>
        public bool IsCustomPropertyStage3Visible
        {
            get { return GetSelectedMode(_selectedThirdBy) == GroupingMode.CustomProperty; }
        }

        /// <summary>Видимость общей панели параметров «Своё свойство».</summary>
        public bool IsCustomPropertyParamsVisible
        {
            get { return IsCustomPropertyStage1Visible || IsCustomPropertyStage2Visible || IsCustomPropertyStage3Visible; }
        }

        #endregion

        #region Команды

        /// <summary>Команда группировки пересечений.</summary>
        public RelayCommand GroupCommand { get; }

        /// <summary>Команда снятия группировки.</summary>
        public RelayCommand UngroupCommand { get; }

        /// <summary>Утверждает коллизии элементов ВИС по сечению и расстоянию между центрами габаритов.</summary>
        public RelayCommand ExcludePipeClashesCommand { get; }

        /// <summary>Команда сохранения настроек.</summary>
        public RelayCommand SaveSettingsCommand { get; }
        public RelayCommand SaveExclusionConfigurationCommand { get; }
        public RelayCommand LoadExclusionConfigurationCommand { get; }

        /// <summary>Команда «Выбрать всё».</summary>
        public RelayCommand SelectAllTestsCommand { get; }

        /// <summary>Команда «Снять выбор».</summary>
        public RelayCommand ClearSelectionCommand { get; }

        public RelayCommand ExpandTreeCommand { get; }
        public RelayCommand CollapseTreeCommand { get; }
        public RelayCommand RefreshTestsCommand { get; }

        #endregion

        #region Подписка на события документа

        /// <summary>Подписывается на изменения документа и обновляет данные в UI.</summary>
        private void RegisterChanges()
        {
            UnRegisterChanges();
            NavisworksApplication.MainDocumentChanged += DocumentSource_Changed;
            NavisworksApplication.Idle += Application_Idle;
            try
            {
                _subscribedDocument = NavisworksApplication.MainDocument;
                if (_subscribedDocument != null)
                {
                    _subscribedDocument.FileNameChanged += DocumentSource_Changed;
                    _subscribedDocument.Models.CollectionChanged += DocumentSource_Changed;
                    _subscribedDocument.Database.Changed += DocumentClashTests_Changed;
                    _subscribedTests = _subscribedDocument.GetClash()?.TestsData;
                    if (_subscribedTests != null) _subscribedTests.Changed += DocumentClashTests_Changed;
                }
            }
            catch (Exception)
            {
                // Документ ещё не загружен
            }

            ReloadPanel();
        }

        /// <summary>Отписывается от событий документа.</summary>
        private void UnRegisterChanges()
        {
            NavisworksApplication.MainDocumentChanged -= DocumentSource_Changed;
            NavisworksApplication.Idle -= Application_Idle;
            try
            {
                if (_subscribedDocument != null)
                {
                    _subscribedDocument.FileNameChanged -= DocumentSource_Changed;
                    _subscribedDocument.Models.CollectionChanged -= DocumentSource_Changed;
                    _subscribedDocument.Database.Changed -= DocumentClashTests_Changed;
                }
            }
            catch (Exception)
            {
                // Игнорируем ошибку при отписке
            }
            try { if (_subscribedTests != null) _subscribedTests.Changed -= DocumentClashTests_Changed; }
            catch (Exception) { }
            _subscribedDocument = null;
            _subscribedTests = null;
        }

        /// <summary>Обработчик изменений в документе: обновляет все данные.</summary>
        private void DocumentClashTests_Changed(object sender, EventArgs e)
        {
            ReloadPanel();
        }

        private void DocumentSource_Changed(object sender, EventArgs e)
        {
            _refreshPending = true;
        }

        private void Application_Idle(object sender, EventArgs e)
        {
            if (!_refreshPending || _isReloading) return;
            _refreshPending = false;
            RegisterChanges();
        }

        private void ReloadPanel()
        {
            if (_isReloading) { _refreshPending = true; return; }
            _isReloading = true;
            try
            {
                GetClashTests();
                CheckPlugin();
                LoadComboBox();
                TryLoadSettingsForCurrentDocument();
                UpdateSelectionSummary();
            }
            finally { _isReloading = false; }
        }

        #endregion

        #region Загрузка данных

        /// <summary>Загружает тесты коллизий из текущего документа.</summary>
        private void GetClashTests()
        {
            var selectedKeys = new HashSet<string>(ClashTests.Where(t => t.IsSelected).Select(t => t.SelectionKey),
                StringComparer.Ordinal);
            var expanded = _allTreeRoots.SelectMany(root => root.AllNodes()).Where(node => node.IsGroup)
                .ToDictionary(node => node.Key, node => node.IsExpanded);
            foreach (ClashTestTreeNode root in _allTreeRoots) root.Dispose();
            _allTreeRoots.Clear();
            foreach (var item in ClashTests)
            {
                item.PropertyChanged -= ClashTestItem_PropertyChanged;
            }

            ClashTests.Clear();
            TestsLoadError = string.Empty;

            try
            {
                DocumentClashTests dct = NavisworksApplication.MainDocument?.GetClash()?.TestsData;
                ClashTestCatalog catalog = ClashTestCatalog.Read(dct?.Tests, selectedKeys);
                foreach (ClashTestItemViewModel vm in catalog.Items)
                {
                    vm.PropertyChanged += ClashTestItem_PropertyChanged;
                    ClashTests.Add(vm);
                }
                if (catalog.Errors.Count > 0)
                    TestsLoadError = $"Не удалось прочитать проверок: {catalog.Errors.Count}. {catalog.Errors[0]}";
            }
            catch (Exception ex)
            {
                TestsLoadError = "Ошибка загрузки проверок: " + ex.Message;
            }

            _allTreeRoots.AddRange(ClashTestTreeBuilder.Build(ClashTests));
            foreach (ClashTestTreeNode node in _allTreeRoots.SelectMany(root => root.AllNodes()).Where(node => node.IsGroup))
            {
                bool wasExpanded;
                if (expanded.TryGetValue(node.Key, out wasExpanded)) node.IsExpanded = wasExpanded;
            }
            RefreshClashTestTree();
            UpdateSelectionSummary();
        }

        /// <summary>Заполняет комбобоксы режимов группировки.</summary>
        private void LoadComboBox()
        {
            GroupByList.Clear();
            GroupThenList.Clear();
            GroupThirdList.Clear();

            foreach (GroupingMode mode in Enum.GetValues(typeof(GroupingMode)).Cast<GroupingMode>())
            {
                string label = GroupingModeOption.GetDisplayName(mode);
                GroupByList.Add(new GroupingModeOption { Mode = mode, DisplayName = label });
                GroupThenList.Add(new GroupingModeOption { Mode = mode, DisplayName = label });
                GroupThirdList.Add(new GroupingModeOption { Mode = mode, DisplayName = label });
            }

            try
            {
                if (NavisworksApplication.MainDocument.Grids.ActiveSystem == null)
                {
                    RemoveModeOption(GroupByList, GroupingMode.GridIntersection);
                    RemoveModeOption(GroupByList, GroupingMode.Level);
                    RemoveModeOption(GroupThenList, GroupingMode.GridIntersection);
                    RemoveModeOption(GroupThenList, GroupingMode.Level);
                    RemoveModeOption(GroupThirdList, GroupingMode.GridIntersection);
                    RemoveModeOption(GroupThirdList, GroupingMode.Level);
                }
            }
            catch (Exception)
            {
                // Документ не готов
            }

            if (GroupByList.Count > 0)
            {
                SelectedGroupBy = GroupByList[0];
            }

            if (GroupThenList.Count > 0)
            {
                SelectedThenBy = GroupThenList[0];
            }

            if (GroupThirdList.Count > 0)
            {
                SelectedThirdBy = GroupThirdList[0];
            }

            RaiseCustomPropertyVisibilityChanged();
        }

        /// <summary>Удаляет указанный режим из списка опций.</summary>
        private static void RemoveModeOption(ObservableCollection<GroupingModeOption> list, GroupingMode mode)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].Mode == mode)
                {
                    list.RemoveAt(i);
                }
            }
        }

        #endregion

        #region Фильтрация

        /// <summary>Фильтрует листья дерева, сохраняя их родительские группы и выбранность скрытых тестов.</summary>
        private void RefreshClashTestTree()
        {
            ClashTestTree.Clear();
            foreach (ClashTestTreeNode root in _allTreeRoots)
                if (root.ApplyFilter((_filterText ?? string.Empty).Trim())) ClashTestTree.Add(root);
            TestsLoadStatus = $"Загружено проверок: {ClashTests.Count}; показано: "
                + ClashTestTree.Sum(root => root.VisibleTests().Count());
        }

        private void SetTreeExpanded(bool expanded)
        {
            foreach (ClashTestTreeNode node in _allTreeRoots.SelectMany(root => root.AllNodes()).Where(node => node.IsGroup))
                node.IsExpanded = expanded;
        }

        #endregion

        #region Проверка состояния

        /// <summary>Обновляет доступность кнопок и комбобоксов.</summary>
        private void CheckPlugin()
        {
            bool hasGroupingCondition =
                GetSelectedMode(_selectedGroupBy) != GroupingMode.None
                || GetSelectedMode(_selectedThenBy) != GroupingMode.None
                || GetSelectedMode(_selectedThirdBy) != GroupingMode.None;

            bool hasStatusSelection =
                _analyzeNewStatus || _analyzeActiveStatus || _analyzeReviewedStatus
                || _analyzeApprovedStatus || _analyzeResolvedStatus;

            bool documentReady = false;
            try
            {
                documentReady = NavisworksApplication.MainDocument != null
                    && !NavisworksApplication.MainDocument.IsClear
                    && NavisworksApplication.MainDocument.GetClash() != null
                    && NavisworksApplication.MainDocument.GetClash().TestsData.Tests.Count > 0;
            }
            catch (Exception)
            {
                // Документ не доступен
            }

            int selectedCount = ClashTests.Count(t => t.IsSelected);

            if (!documentReady)
            {
                CanGroup = false;
                AreComboBoxesEnabled = false;
                CanUngroup = false;
            }
            else
            {
                CanGroup = selectedCount > 0 && hasGroupingCondition && hasStatusSelection;
                AreComboBoxesEnabled = true;
                CanUngroup = selectedCount > 0;
            }
        }

        #endregion

        #region Выделение элементов

        /// <summary>Обработчик изменения свойства IsSelected у элемента списка.</summary>
        private void ClashTestItem_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ClashTestItemViewModel.IsSelected))
            {
                UpdateSelectionSummary();
                CheckPlugin();
            }
        }

        /// <summary>Обновляет счётчик выбранных тестов и информацию о последнем выбранном.</summary>
        private void UpdateSelectionSummary()
        {
            int count = ClashTests.Count(t => t.IsSelected);
            SelectedTestsCountText = $"Выбрано тестов: {count}";

            var lastSelected = ClashTests.LastOrDefault(t => t.IsSelected);
            if (lastSelected != null)
            {
                SelectedTestDisplayName = lastSelected.DisplayName;
                SelectionAName = lastSelected.SelectionAName;
                SelectionBName = lastSelected.SelectionBName;
            }
            else
            {
                SelectedTestDisplayName = string.Empty;
                SelectionAName = string.Empty;
                SelectionBName = string.Empty;
            }
        }

        #endregion

        #region Команды: реализация

        /// <summary>Выполняет группировку пересечений в выбранных тестах.</summary>
        private void ExecuteGroup()
        {
            var selectedItems = ClashTests.Where(t => t.IsSelected).ToList();
            if (selectedItems.Count == 0)
            {
                return;
            }

            bool groupingPerformed = false;
            UnRegisterChanges();

            try
            {
                GroupingMode groupByMode = GetSelectedMode(_selectedGroupBy);
                GroupingMode thenByMode = GetSelectedMode(_selectedThenBy);
                GroupingMode thirdByMode = GetSelectedMode(_selectedThirdBy);

                string customStage1A = null;
                string customStage1B = null;
                string customStage2A = null;
                string customStage2B = null;
                string customStage3A = null;
                string customStage3B = null;

                if (groupByMode == GroupingMode.CustomProperty)
                {
                    customStage1A = _customPropertyStage1A?.Trim();
                    customStage1B = _customPropertyStage1B?.Trim();
                    if (string.IsNullOrEmpty(customStage1A) || string.IsNullOrEmpty(customStage1B))
                    {
                        MessageBox.Show(
                            "Для первого уровня («Группировать по» -> «Своё свойство») укажите имя параметра для выбора A и для выбора B.",
                            "SmartGroupClashes",
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                        return;
                    }
                }

                if (thenByMode == GroupingMode.CustomProperty)
                {
                    customStage2A = _customPropertyStage2A?.Trim();
                    customStage2B = _customPropertyStage2B?.Trim();
                    if (string.IsNullOrEmpty(customStage2A) || string.IsNullOrEmpty(customStage2B))
                    {
                        MessageBox.Show(
                            "Для второго уровня («Затем по» -> «Своё свойство») укажите имя параметра для выбора A и для выбора B.",
                            "SmartGroupClashes",
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                        return;
                    }
                }

                if (thirdByMode == GroupingMode.CustomProperty)
                {
                    customStage3A = _customPropertyStage3A?.Trim();
                    customStage3B = _customPropertyStage3B?.Trim();
                    if (string.IsNullOrEmpty(customStage3A) || string.IsNullOrEmpty(customStage3B))
                    {
                        MessageBox.Show(
                            "Для третьего уровня («И затем по» -> «Своё свойство») укажите имя параметра для выбора A и для выбора B.",
                            "SmartGroupClashes",
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                        return;
                    }
                }

                foreach (var selectedItem in selectedItems)
                {
                    ClashTest clashTest = selectedItem.ClashTest;
                    if (clashTest.Children.Count != 0)
                    {
                        if (groupByMode != GroupingMode.None
                            || thenByMode != GroupingMode.None
                            || thirdByMode != GroupingMode.None)
                        {
                            bool grouped = GroupingFunctions.GroupClashes(
                                clashTest,
                                groupByMode,
                                thenByMode,
                                thirdByMode,
                                _keepExistingGroups,
                                _skipFixedGroups,
                                _analyzeNewStatus,
                                _analyzeActiveStatus,
                                _analyzeReviewedStatus,
                                _analyzeApprovedStatus,
                                _analyzeResolvedStatus,
                                customStage1A,
                                customStage1B,
                                customStage2A,
                                customStage2B,
                                customStage3A,
                                customStage3B);
                            groupingPerformed = groupingPerformed || grouped;
                        }
                    }
                }

                if (groupingPerformed)
                {
                    try
                    {
                        MessageBox.Show(
                            "Группировка выполнена успешно.",
                            "SmartGroupClashes",
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
                    }
                    catch (Exception notifyEx)
                    {
                        MessageBox.Show(
                            "Группировка выполнена, но завершить интерфейс без ошибок не удалось: " + notifyEx.Message,
                            "SmartGroupClashes",
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                    }
                }
                else
                {
                    MessageBox.Show(
                        "Нет пересечений для группировки.",
                        "SmartGroupClashes",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Во время группировки произошла ошибка: " + ex.Message,
                    "SmartGroupClashes",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            finally
            {
                RegisterChanges();
            }
        }

        /// <summary>Снимает группировку в выбранных тестах.</summary>
        private void ExecuteUngroup()
        {
            var selectedItems = ClashTests.Where(t => t.IsSelected).ToList();
            if (selectedItems.Count == 0)
            {
                return;
            }

            UnRegisterChanges();
            try
            {
                foreach (var selectedItem in selectedItems)
                {
                    ClashTest clashTest = selectedItem.ClashTest;
                    if (clashTest.Children.Count != 0)
                    {
                        GroupingFunctions.UnGroupClashes(clashTest);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Ошибка при снятии группировки: " + ex.Message,
                    "SmartGroupClashes",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            finally
            {
                RegisterChanges();
            }
        }

        private void ExecuteExcludePipeClashes()
        {
            MepSizeLimits sizeLimits;
            if (!TryReadSizeLimits(out sizeLimits))
            {
                MessageBox.Show(ExclusionSizeLimitError, "SmartGroupClashes",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            double distanceMm;
            if (!PipeExclusionRule.TryParseDistanceMm(_exclusionDistanceMmText, out distanceMm))
            {
                MessageBox.Show(ExclusionDistanceError, "SmartGroupClashes",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var selectedItems = ClashTests.Where(t => t.IsSelected).ToList();
            var selectedTests = selectedItems.Select(t => t.ClashTest).ToList();
            if (selectedTests.Count == 0) return;
            var selectedKeys = new HashSet<string>(selectedItems.Select(t => t.SelectionKey), StringComparer.Ordinal);

            UnRegisterChanges();
            try
            {
                ClashExclusionSummary summary = PipeClashExclusion.Apply(
                    NavisworksApplication.MainDocument, selectedTests, IncludeSinglePipeExclusion, distanceMm, sizeLimits);
                string reportText =
                    $"Допуски сечения, мм (строго меньше): трубы {sizeLimits.PipeMm:G}; воздуховоды {sizeLimits.DuctMm:G}; лотки {sizeLimits.CableTrayMm:G}; короба {sizeLimits.BoxMm:G}\n"
                    + $"Допустимое расстояние: {distanceMm:G} мм\n"
                    + $"Проверено коллизий: {summary.Examined}\n"
                    + $"Переведено в «Утверждено»: {summary.Approved}\n"
                    + $"Уже утверждены или устранены: {summary.AlreadyClosed}\n"
                    + $"Пропущено из-за неполных данных: {summary.MissingData}\n"
                    + $"Не соответствуют правилу: {summary.OutsideRule}\n\n"
                    + summary.DescribeSkips() + "\n\n"
                    + (IncludeSinglePipeExclusion
                        ? $"Одиночный элемент ВИС с сечением меньше допуска своей категории и второй участник из модели ВИС: в радиусе {distanceMm:G} мм нет других труб, воздуховодов, лотков или коробов любого размера. Проверены центры габаритов элементов всей модели."
                        : "Каждый участник проверен по допуску своей категории: диаметр либо обе стороны прямоугольника. Расстояние рассчитано между центрами габаритов, а не между осями.");
                var report = new ClashExclusionReportWindow(reportText, summary.SkippedClashes);
                var ownerHandle = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
                if (ownerHandle != IntPtr.Zero) new System.Windows.Interop.WindowInteropHelper(report).Owner = ownerHandle;
                report.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось применить правило исключения:\n" + ex,
                    "SmartGroupClashes", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                RegisterChanges();
                foreach (var item in ClashTests) item.IsSelected = selectedKeys.Contains(item.SelectionKey);
                CheckPlugin();
            }
        }

        private void ExecuteSaveExclusionConfiguration()
        {
            MepSizeLimits sizes;
            double distance;
            if (!TryReadSizeLimits(out sizes) || !PipeExclusionRule.TryParseDistanceMm(_exclusionDistanceMmText, out distance))
            {
                MessageBox.Show(string.Join("\n", new[] { ExclusionSizeLimitError, ExclusionDistanceError }.Where(s => !string.IsNullOrEmpty(s))),
                    "Конфигурация исключений", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Сохранить конфигурацию исключений", FileName = "Исключения.sgcexclusions.xml",
                Filter = "Конфигурация исключений (*.sgcexclusions.xml)|*.sgcexclusions.xml",
                DefaultExt = ".sgcexclusions.xml", AddExtension = true, OverwritePrompt = true,
            };
            if (dialog.ShowDialog() != true) return;
            try
            {
                new ExclusionConfiguration(sizes, distance, IncludeSinglePipeExclusion).Save(dialog.FileName);
                ExclusionConfigurationStatus = "Сохранено: " + IOPath.GetFileName(dialog.FileName);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось сохранить конфигурацию:\n" + ex.Message, "Конфигурация исключений",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ExecuteLoadExclusionConfiguration()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Загрузить конфигурацию исключений", CheckFileExists = true, Multiselect = false,
                Filter = "Конфигурация исключений (*.sgcexclusions.xml)|*.sgcexclusions.xml|XML-файлы (*.xml)|*.xml",
            };
            if (dialog.ShowDialog() != true) return;
            try
            {
                // Полная проверка файла завершается до изменения любого поля панели.
                ExclusionConfiguration configuration = ExclusionConfiguration.Load(dialog.FileName);
                bool wasApplying = _isApplyingSettings;
                _isApplyingSettings = true;
                try
                {
                    PipeSizeLimitMmText = configuration.SizeLimits.PipeMm.ToString("R", CultureInfo.InvariantCulture);
                    DuctSizeLimitMmText = configuration.SizeLimits.DuctMm.ToString("R", CultureInfo.InvariantCulture);
                    CableTraySizeLimitMmText = configuration.SizeLimits.CableTrayMm.ToString("R", CultureInfo.InvariantCulture);
                    BoxSizeLimitMmText = configuration.SizeLimits.BoxMm.ToString("R", CultureInfo.InvariantCulture);
                    ExclusionDistanceMmText = configuration.DistanceMm.ToString("R", CultureInfo.InvariantCulture);
                    IncludeSinglePipeExclusion = configuration.IncludeSingleElement;
                }
                finally { _isApplyingSettings = wasApplying; }
                ExclusionConfigurationStatus = "Загружено: " + IOPath.GetFileName(dialog.FileName);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось загрузить конфигурацию:\n" + ex.Message, "Конфигурация исключений",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>Сохраняет настройки принудительно.</summary>
        private void ExecuteSaveSettings()
        {
            if (!IsExclusionSizeLimitValid)
            {
                MessageBox.Show(ExclusionSizeLimitError, "SmartGroupClashes",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!IsExclusionDistanceValid)
            {
                MessageBox.Show(ExclusionDistanceError, "SmartGroupClashes",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            SaveCurrentSettingsForDocument(force: true);
        }

        /// <summary>Выделяет все видимые тесты.</summary>
        private void ExecuteSelectAll()
        {
            foreach (INumberedClashTestItem item in ClashTestTree.SelectMany(root => root.VisibleTests()))
                item.IsSelected = true;
        }

        /// <summary>Снимает выбор со всех тестов.</summary>
        private void ExecuteClearSelection()
        {
            foreach (var item in ClashTests)
            {
                item.IsSelected = false;
            }
        }

        #endregion

        #region Видимость пользовательских свойств

        /// <summary>Возвращает режим группировки из выбранной опции или None.</summary>
        private static GroupingMode GetSelectedMode(GroupingModeOption option)
        {
            return option?.Mode ?? GroupingMode.None;
        }

        /// <summary>Реагирует на смену режима группировки: обновляет видимость и автосохранение.</summary>
        private void OnGroupingModeChanged()
        {
            RaiseCustomPropertyVisibilityChanged();
            CheckPlugin();
            AutoSaveSettingsIfMissingForDocument();
        }

        /// <summary>Реагирует на изменение настроек: обновляет состояние и автосохранение.</summary>
        private void OnSettingChanged()
        {
            CheckPlugin();
            AutoSaveSettingsIfMissingForDocument();
        }

        /// <summary>Уведомляет UI об изменении вычисляемых свойств видимости.</summary>
        private void RaiseCustomPropertyVisibilityChanged()
        {
            OnPropertyChanged(nameof(IsCustomPropertyStage1Visible));
            OnPropertyChanged(nameof(IsCustomPropertyStage2Visible));
            OnPropertyChanged(nameof(IsCustomPropertyStage3Visible));
            OnPropertyChanged(nameof(IsCustomPropertyParamsVisible));
        }

        #endregion

        #region Настройки (загрузка/сохранение)

        private void LoadSizeLimits(IDictionary<string, string> settings)
        {
            PipeSizeLimitMmText = MepSizeLimits.ReadSetting(settings, MepSizeLimits.PipeKey);
            DuctSizeLimitMmText = MepSizeLimits.ReadSetting(settings, MepSizeLimits.DuctKey);
            CableTraySizeLimitMmText = MepSizeLimits.ReadSetting(settings, MepSizeLimits.CableTrayKey);
            BoxSizeLimitMmText = MepSizeLimits.ReadSetting(settings, MepSizeLimits.BoxKey);
        }

        /// <summary>Загружает настройки из cfg-файла для текущего документа.</summary>
        private void TryLoadSettingsForCurrentDocument()
        {
            string documentKey = GetCurrentDocumentSettingsKey();
            if (string.IsNullOrWhiteSpace(documentKey))
            {
                return;
            }

            if (string.Equals(_loadedSettingsDocumentKey, documentKey, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            string cfgPath = GetSettingsFilePath(documentKey);
            if (!File.Exists(cfgPath))
            {
                _isApplyingSettings = true;
                try
                {
                    ExclusionDistanceMmText = PipeExclusionRule.DefaultDistanceMm.ToString(CultureInfo.InvariantCulture);
                    LoadSizeLimits(new Dictionary<string, string>());
                }
                finally { _isApplyingSettings = false; }
                _loadedSettingsDocumentKey = documentKey;
                return;
            }

            Dictionary<string, string> map = ReadSettingsMap(cfgPath);
            _isApplyingSettings = true;
            try
            {
                KeepExistingGroups = ParseBool(map, "KeepExistingGroups", false);
                SkipFixedGroups = ParseBool(map, "SkipFixedGroups", true);
                IncludeSinglePipeExclusion = ParseBool(map, "IncludeSinglePipeExclusion", true);
                ExclusionDistanceMmText = map.ContainsKey("ExclusionDistanceMm")
                    ? ParseText(map, "ExclusionDistanceMm")
                    : PipeExclusionRule.DefaultDistanceMm.ToString(CultureInfo.InvariantCulture);
                LoadSizeLimits(map);
                AnalyzeNewStatus = ParseBool(map, "AnalyzeStatusNew", true);
                AnalyzeActiveStatus = ParseBool(map, "AnalyzeStatusActive", true);
                AnalyzeReviewedStatus = ParseBool(map, "AnalyzeStatusReviewed", true);
                AnalyzeApprovedStatus = ParseBool(map, "AnalyzeStatusApproved", true);
                AnalyzeResolvedStatus = ParseBool(map, "AnalyzeStatusResolved", false);

                SetModeSelectionFromName(GroupByList, ParseText(map, "GroupByMode"), v => SelectedGroupBy = v);
                SetModeSelectionFromName(GroupThenList, ParseText(map, "ThenByMode"), v => SelectedThenBy = v);
                SetModeSelectionFromName(GroupThirdList, ParseText(map, "ThirdByMode"), v => SelectedThirdBy = v);

                ApplySelectedTests(ParseText(map, "SelectedTests"));

                CustomPropertyStage1A = ParseText(map, "CustomPropertyStage1A");
                CustomPropertyStage1B = ParseText(map, "CustomPropertyStage1B");
                CustomPropertyStage2A = ParseText(map, "CustomPropertyStage2A");
                CustomPropertyStage2B = ParseText(map, "CustomPropertyStage2B");
                CustomPropertyStage3A = ParseText(map, "CustomPropertyStage3A");
                CustomPropertyStage3B = ParseText(map, "CustomPropertyStage3B");
            }
            finally
            {
                _isApplyingSettings = false;
            }

            RaiseCustomPropertyVisibilityChanged();
            CheckPlugin();
            _loadedSettingsDocumentKey = documentKey;
        }

        /// <summary>Автосохранение настроек, если файл ещё не существует.</summary>
        private void AutoSaveSettingsIfMissingForDocument()
        {
            SaveCurrentSettingsForDocument(force: false);
        }

        /// <summary>Сохраняет текущие настройки в cfg-файл.</summary>
        private void SaveCurrentSettingsForDocument(bool force)
        {
            if (_isApplyingSettings)
            {
                return;
            }

            double distanceMm;
            if (!PipeExclusionRule.TryParseDistanceMm(_exclusionDistanceMmText, out distanceMm)) return;
            MepSizeLimits sizeLimits;
            if (!TryReadSizeLimits(out sizeLimits)) return;

            string documentKey = GetCurrentDocumentSettingsKey();
            if (string.IsNullOrWhiteSpace(documentKey))
            {
                return;
            }

            string cfgPath = GetSettingsFilePath(documentKey);
            if (!force && File.Exists(cfgPath))
            {
                return;
            }

            try
            {
                string cfgDir = IOPath.GetDirectoryName(cfgPath);
                if (!string.IsNullOrWhiteSpace(cfgDir))
                {
                    Directory.CreateDirectory(cfgDir);
                }

                List<string> lines = new List<string>
                {
                    "KeepExistingGroups=" + (_keepExistingGroups ? "true" : "false"),
                    "SkipFixedGroups=" + (_skipFixedGroups ? "true" : "false"),
                    "IncludeSinglePipeExclusion=" + (_includeSinglePipeExclusion ? "true" : "false"),
                    "ExclusionDistanceMm=" + distanceMm.ToString("R", CultureInfo.InvariantCulture),
                    MepSizeLimits.PipeKey + "=" + sizeLimits.PipeMm.ToString("R", CultureInfo.InvariantCulture),
                    MepSizeLimits.DuctKey + "=" + sizeLimits.DuctMm.ToString("R", CultureInfo.InvariantCulture),
                    MepSizeLimits.CableTrayKey + "=" + sizeLimits.CableTrayMm.ToString("R", CultureInfo.InvariantCulture),
                    MepSizeLimits.BoxKey + "=" + sizeLimits.BoxMm.ToString("R", CultureInfo.InvariantCulture),
                    "AnalyzeStatusNew=" + (_analyzeNewStatus ? "true" : "false"),
                    "AnalyzeStatusActive=" + (_analyzeActiveStatus ? "true" : "false"),
                    "AnalyzeStatusReviewed=" + (_analyzeReviewedStatus ? "true" : "false"),
                    "AnalyzeStatusApproved=" + (_analyzeApprovedStatus ? "true" : "false"),
                    "AnalyzeStatusResolved=" + (_analyzeResolvedStatus ? "true" : "false"),
                    "GroupByMode=" + GetSelectedMode(_selectedGroupBy),
                    "ThenByMode=" + GetSelectedMode(_selectedThenBy),
                    "ThirdByMode=" + GetSelectedMode(_selectedThirdBy),
                    "SelectedTests=" + EscapeCfgValue(GetSelectedTestsValue()),
                    "CustomPropertyStage1A=" + EscapeCfgValue(_customPropertyStage1A),
                    "CustomPropertyStage1B=" + EscapeCfgValue(_customPropertyStage1B),
                    "CustomPropertyStage2A=" + EscapeCfgValue(_customPropertyStage2A),
                    "CustomPropertyStage2B=" + EscapeCfgValue(_customPropertyStage2B),
                    "CustomPropertyStage3A=" + EscapeCfgValue(_customPropertyStage3A),
                    "CustomPropertyStage3B=" + EscapeCfgValue(_customPropertyStage3B),
                };

                File.WriteAllLines(cfgPath, lines, Encoding.UTF8);
                _loadedSettingsDocumentKey = documentKey;
            }
            catch (Exception)
            {
                // Ошибка записи настроек не должна прерывать работу
            }
        }

        /// <summary>Возвращает список выбранных тестов как строку с разделителем ';'.</summary>
        private string GetSelectedTestsValue()
        {
            List<string> selectedNames = new List<string>();
            foreach (var item in ClashTests.Where(t => t.IsSelected))
            {
                string name = item.DisplayName?.Trim();
                if (!string.IsNullOrWhiteSpace(name))
                {
                    selectedNames.Add(name.Replace(";", "\\;"));
                }
            }

            return string.Join(";", selectedNames);
        }

        /// <summary>Применяет выбор тестов по сохранённому списку имён.</summary>
        private void ApplySelectedTests(string serializedSelectedTests)
        {
            foreach (var item in ClashTests)
            {
                item.IsSelected = false;
            }

            if (string.IsNullOrWhiteSpace(serializedSelectedTests))
            {
                return;
            }

            HashSet<string> savedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string token in SplitEscapedBySemicolon(serializedSelectedTests))
            {
                string cleaned = token?.Trim();
                if (!string.IsNullOrWhiteSpace(cleaned))
                {
                    savedNames.Add(cleaned);
                }
            }

            if (savedNames.Count == 0)
            {
                return;
            }

            foreach (var item in ClashTests)
            {
                string name = item.DisplayName?.Trim();
                if (!string.IsNullOrWhiteSpace(name) && savedNames.Contains(name))
                {
                    item.IsSelected = true;
                }
            }
        }

        /// <summary>Выбирает режим группировки в списке по имени enum.</summary>
        private static void SetModeSelectionFromName(
            ObservableCollection<GroupingModeOption> list,
            string modeName,
            Action<GroupingModeOption> setter)
        {
            if (string.IsNullOrWhiteSpace(modeName))
            {
                return;
            }

            foreach (var option in list)
            {
                if (string.Equals(option.Mode.ToString(), modeName, StringComparison.OrdinalIgnoreCase))
                {
                    setter(option);
                    return;
                }
            }
        }

        #endregion

        #region Утилиты cfg

        /// <summary>Экранирует спецсимволы для записи в cfg.</summary>
        private static string EscapeCfgValue(string value)
        {
            return (value ?? string.Empty)
                .Replace("\\", "\\\\")
                .Replace("\r", string.Empty)
                .Replace("\n", "\\n");
        }

        /// <summary>Восстанавливает экранированные символы при чтении cfg.</summary>
        private static string UnescapeCfgValue(string value)
        {
            return (value ?? string.Empty)
                .Replace("\\n", "\n")
                .Replace("\\\\", "\\");
        }

        /// <summary>Читает cfg-файл в словарь ключ-значение.</summary>
        private static Dictionary<string, string> ReadSettingsMap(string cfgPath)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string line in File.ReadAllLines(cfgPath, Encoding.UTF8))
                {
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }

                    int separatorIndex = line.IndexOf('=');
                    if (separatorIndex <= 0)
                    {
                        continue;
                    }

                    string key = line.Substring(0, separatorIndex).Trim();
                    string val = line.Substring(separatorIndex + 1);
                    map[key] = UnescapeCfgValue(val);
                }
            }
            catch (Exception)
            {
                // Ошибка чтения не должна прерывать работу
            }

            return map;
        }

        /// <summary>Возвращает строковое значение из словаря или пустую строку.</summary>
        private static string ParseText(Dictionary<string, string> map, string key)
        {
            string value;
            if (map.TryGetValue(key, out value))
            {
                return value ?? string.Empty;
            }

            return string.Empty;
        }

        /// <summary>Возвращает булево значение из словаря или значение по умолчанию.</summary>
        private static bool ParseBool(Dictionary<string, string> map, string key, bool defaultValue)
        {
            string value;
            if (!map.TryGetValue(key, out value))
            {
                return defaultValue;
            }

            bool parsed;
            if (bool.TryParse(value, out parsed))
            {
                return parsed;
            }

            return defaultValue;
        }

        /// <summary>Возвращает ключ настроек текущего документа.</summary>
        private static string GetCurrentDocumentSettingsKey()
        {
            try
            {
                if (NavisworksApplication.MainDocument == null || NavisworksApplication.MainDocument.IsClear)
                {
                    return null;
                }

                string fullPath = NavisworksApplication.MainDocument.FileName;
                if (string.IsNullOrWhiteSpace(fullPath))
                {
                    return null;
                }

                return IOPath.GetFileNameWithoutExtension(fullPath);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Возвращает каталог хранения пользовательских настроек.</summary>
        private static string GetSettingsRootDirectory()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return IOPath.Combine(appData, "SmartGroupClashes", "settings");
        }

        /// <summary>Формирует полный путь к cfg-файлу настроек.</summary>
        private static string GetSettingsFilePath(string documentKey)
        {
            string safeDocumentKey = SanitizeFileName(documentKey);
            return IOPath.Combine(GetSettingsRootDirectory(), safeDocumentKey + ".cfg");
        }

        /// <summary>Приводит строку к безопасному имени файла.</summary>
        private static string SanitizeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return "unnamed";
            }

            char[] invalidChars = IOPath.GetInvalidFileNameChars();
            StringBuilder builder = new StringBuilder(name.Length);
            foreach (char c in name)
            {
                bool isInvalid = invalidChars.Contains(c);
                builder.Append(isInvalid ? '_' : c);
            }

            string cleaned = builder.ToString().Trim();
            return string.IsNullOrWhiteSpace(cleaned) ? "unnamed" : cleaned;
        }

        /// <summary>Делит строку по ';' с поддержкой экранирования '\;'.</summary>
        private static List<string> SplitEscapedBySemicolon(string value)
        {
            List<string> parts = new List<string>();
            if (string.IsNullOrEmpty(value))
            {
                return parts;
            }

            StringBuilder current = new StringBuilder();
            bool escape = false;
            foreach (char c in value)
            {
                if (escape)
                {
                    current.Append(c);
                    escape = false;
                    continue;
                }

                if (c == '\\')
                {
                    escape = true;
                    continue;
                }

                if (c == ';')
                {
                    parts.Add(current.ToString());
                    current.Clear();
                    continue;
                }

                current.Append(c);
            }

            if (escape)
            {
                current.Append('\\');
            }

            parts.Add(current.ToString());
            return parts;
        }

        #endregion
    }
}
