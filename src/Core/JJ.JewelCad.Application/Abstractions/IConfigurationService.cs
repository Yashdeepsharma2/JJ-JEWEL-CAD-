namespace JJ.JewelCad.Application.Abstractions;

public interface IConfigurationService
{
    public T GetRequired<T>() where T : class;
    public T? Get<T>() where T : class;
    public string EnvironmentName { get; }
    public string ApplicationName { get; }
}
