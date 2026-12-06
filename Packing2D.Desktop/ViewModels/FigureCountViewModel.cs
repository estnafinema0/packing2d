namespace Packing2D.Desktop.ViewModels
{
    /// <summary>Сколько фигур одного типоразмера требуется упаковать</summary>
    public sealed class FigureCountViewModel : ViewModelBase
    {
        private int count;

        public FigureCountViewModel(Figure figure, int count)
        {
            Figure = figure;
            this.count = count;
        }

        public Figure Figure { get; }

        public string Title => $"{Figure.Width} × {Figure.Height}";

        public int Count
        {
            get => count;
            set => SetProperty(ref count, value);
        }
    }
}
