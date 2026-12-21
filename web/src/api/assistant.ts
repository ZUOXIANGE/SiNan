import { apiClient } from './client';

export interface AnalysisFinding {
  category: string;
  code: string;
  severity: 'Info' | 'Warning' | 'Critical';
  title: string;
  detail: string;
  resourceType: string | null;
  resourceId: string | null;
}

export interface AnalysisReport {
  category: string;
  generatedAt: string;
  findings: AnalysisFinding[];
  criticalCount: number;
  warningCount: number;
}

export interface AnalysisResponse {
  configuration: AnalysisReport;
  services: AnalysisReport;
  risks: AnalysisReport;
}

export interface AssistantAnswer {
  question: string;
  modelConfigured: boolean;
  answer: string | null;
  findings: {
    configuration: AnalysisFinding[];
    services: AnalysisFinding[];
    risks: AnalysisFinding[];
  };
  note: string | null;
}

export async function fetchAnalysis(): Promise<AnalysisResponse> {
  const { data } = await apiClient.get<AnalysisResponse>('/assistant/analysis');
  return data;
}

export async function askAssistant(question: string): Promise<AssistantAnswer> {
  const { data } = await apiClient.post<AssistantAnswer>('/assistant/ask', { question });
  return data;
}
